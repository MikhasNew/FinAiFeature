using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Append-only JSONL log storage with a single background writer.
    /// Diagnostics must never throw into application code, therefore every public
    /// operation swallows storage failures.
    /// </summary>
    public sealed class JsonlLogStore : IAsyncDisposable
    {
        private readonly DiagnosticsOptions _options;
        private readonly Redactor _redactor;
        private readonly Channel<LogRecord> _channel;
        private readonly Task _writerTask;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private readonly CancellationTokenSource _cts = new();
        private int _pendingWrites;
        private int _segment;
        private string? _currentPath;
        private DateOnly _currentDate;
        private long _currentLength;

        public JsonlLogStore(DiagnosticsOptions options, Redactor redactor)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));

            try
            {
                Directory.CreateDirectory(_options.LogsDirectory);
            }
            catch
            {
                // Diagnostics must never throw into startup (e.g. LogsDirectory is a
                // file or unwritable): the writer drops records until a later write
                // succeeds, and reads simply find nothing.
            }

            var capacity = Math.Max(1, _options.LogChannelCapacity);
            _channel = Channel.CreateBounded<LogRecord>(new BoundedChannelOptions(capacity)
            {
                // Wait mode is required for exact pending accounting: TryWrite returns
                // false when full (Enqueue then decrements). DropOldest/DropWrite return
                // true even for dropped/evicted items, leaking _pendingWrites and making
                // Flush/Clear burn the full timeout after the first overflow.
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false
            });

            _writerTask = Task.Run(ProcessQueueAsync);
        }

        public void Enqueue(LogRecord record)
        {
            if (!_options.Enabled || record == null)
            {
                return;
            }

            try
            {
                Interlocked.Increment(ref _pendingWrites);
                if (!_channel.Writer.TryWrite(record))
                {
                    Interlocked.Decrement(ref _pendingWrites);
                }
            }
            catch
            {
                Interlocked.Decrement(ref _pendingWrites);
                // Diagnostics must never break the caller.
            }
        }

        /// <summary>
        /// Writes a dedicated crash file and appends the record to the regular log.
        /// Used for unhandled exceptions where the process may terminate immediately.
        /// </summary>
        public async Task WriteCriticalAsync(LogRecord record, CancellationToken cancellationToken = default)
        {
            if (!_options.Enabled || record == null)
            {
                return;
            }

            try
            {
                await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    Directory.CreateDirectory(_options.LogsDirectory);
                    var crashPath = Path.Combine(
                        _options.LogsDirectory,
                        $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");

                    var json = JsonSerializer.Serialize(record, DiagnosticsJson.Indented);
                    await File.WriteAllTextAsync(crashPath, json, Encoding.UTF8, cancellationToken)
                        .ConfigureAwait(false);

                    await AppendCoreAsync(record, cancellationToken).ConfigureAwait(false);
                    CleanupOldFiles();
                }
                finally
                {
                    _writeLock.Release();
                }
            }
            catch
            {
                // Never propagate diagnostics failures.
            }
        }

        public async Task<IReadOnlyList<LogRecord>> ReadRecentAsync(
            int maxRecords,
            CancellationToken cancellationToken = default)
        {
            var result = new List<LogRecord>();
            if (maxRecords <= 0 || !Directory.Exists(_options.LogsDirectory))
            {
                return result;
            }

            try
            {
                var files = new DirectoryInfo(_options.LogsDirectory)
                    .GetFiles("app-*.jsonl")
                    .OrderBy(file => file.LastWriteTimeUtc)
                    .ToList();

                foreach (var file in files)
                {
                    await foreach (var record in ReadFileAsync(file.FullName, cancellationToken)
                                       .ConfigureAwait(false))
                    {
                        result.Add(record);
                    }
                }
            }
            catch
            {
                // Return whatever was read so far.
            }

            return result.Count <= maxRecords
                ? result
                : result.Skip(result.Count - maxRecords).ToList();
        }

        public async Task<IReadOnlyList<LogRecord>> ReadCrashesAsync(
            int maxRecords,
            CancellationToken cancellationToken = default)
        {
            var result = new List<LogRecord>();
            if (maxRecords <= 0 || !Directory.Exists(_options.LogsDirectory))
            {
                return result;
            }

            try
            {
                var files = new DirectoryInfo(_options.LogsDirectory)
                    .GetFiles("crash-*.json")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Take(maxRecords);

                foreach (var file in files)
                {
                    try
                    {
                        var json = await File.ReadAllTextAsync(file.FullName, cancellationToken)
                            .ConfigureAwait(false);
                        var record = JsonSerializer.Deserialize<LogRecord>(json, DiagnosticsJson.Indented);
                        if (record != null && DiagnosticsOptions.IsSupportedSchemaVersion(record.Schema))
                        {
                            result.Add(record);
                        }
                    }
                    catch
                    {
                        // Ignore a single malformed crash file.
                    }
                }
            }
            catch
            {
                // Ignore directory failures.
            }

            return result;
        }

        public async Task ClearAsync()
        {
            try
            {
                await FlushAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                await _writeLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (!Directory.Exists(_options.LogsDirectory))
                    {
                        return;
                    }

                    foreach (var file in new DirectoryInfo(_options.LogsDirectory)
                                 .GetFiles("app-*.jsonl")
                                 .Concat(new DirectoryInfo(_options.LogsDirectory).GetFiles("crash-*.json")))
                    {
                        try
                        {
                            file.Delete();
                        }
                        catch
                        {
                            // Best effort.
                        }
                    }

                    _currentPath = null;
                    _currentLength = 0;
                }
                finally
                {
                    _writeLock.Release();
                }
            }
            catch
            {
                // Best effort.
            }
        }

        public async Task FlushAsync(TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while ((_channel.Reader.Count > 0 || Volatile.Read(ref _pendingWrites) > 0) &&
                   DateTime.UtcNow < deadline)
            {
                await Task.Delay(25).ConfigureAwait(false);
            }

            // Also wait for a concurrent critical write that already holds the lock.
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return;
            }

            try
            {
                if (await _writeLock.WaitAsync(remaining).ConfigureAwait(false))
                {
                    _writeLock.Release();
                }
            }
            catch
            {
                // Best effort.
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                _channel.Writer.TryComplete();
                await _writerTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown races.
            }

            try
            {
                _cts.Cancel();
            }
            catch
            {
                // Ignore.
            }

            _cts.Dispose();
            _writeLock.Dispose();
        }

        private async Task ProcessQueueAsync()
        {
            try
            {
                await foreach (var record in _channel.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
                {
                    try
                    {
                        await AppendAsync(record, _cts.Token).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Drop a single record, keep the writer alive.
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _pendingWrites);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown.
            }
        }

        private async Task AppendAsync(LogRecord record, CancellationToken cancellationToken)
        {
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await AppendCoreAsync(record, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        private async Task AppendCoreAsync(LogRecord record, CancellationToken cancellationToken)
        {
            var bytes = Serialize(record);
            var path = EnsureCurrentFile(record.Ts);

            await using var stream = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);

            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            _currentLength += bytes.Length;
        }

        private byte[] Serialize(LogRecord record)
        {
            var json = JsonSerializer.Serialize(record, DiagnosticsJson.Compact);
            var bytes = Encoding.UTF8.GetBytes(json + "\n");

            if (bytes.Length <= _options.MaxRecordBytes)
            {
                return bytes;
            }

            // Degrade the record instead of dropping it entirely.
            record.Breadcrumbs = null;
            record.Context = null;
            if (record.Exception?.Stack != null)
            {
                record.Exception.Stack = record.Exception.Stack.Take(5).ToList();
            }

            if (record.Message != null && record.Message.Length > 500)
            {
                record.Message = record.Message.Substring(0, 500) + "...";
            }

            json = JsonSerializer.Serialize(record, DiagnosticsJson.Compact);
            return Encoding.UTF8.GetBytes(json + "\n");
        }

        private string EnsureCurrentFile(DateTimeOffset timestamp)
        {
            var date = DateOnly.FromDateTime(timestamp.UtcDateTime);

            if (_currentPath == null || date != _currentDate || _currentLength >= _options.MaxLogFileBytes)
            {
                _currentDate = date;
                _segment = 1;

                string path;
                do
                {
                    path = Path.Combine(_options.LogsDirectory, $"app-{date:yyyyMMdd}-{_segment:000}.jsonl");
                    _segment++;
                }
                while (File.Exists(path) &&
                       new FileInfo(path).Length >= _options.MaxLogFileBytes &&
                       _segment < 1000);

                _currentPath = path;
                _currentLength = File.Exists(path) ? new FileInfo(path).Length : 0;

                CleanupOldFiles();
            }

            return _currentPath!;
        }

        private void CleanupOldFiles()
        {
            try
            {
                var directory = new DirectoryInfo(_options.LogsDirectory);
                var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, _options.RetentionDays));
                var maxFiles = Math.Max(1, _options.MaxLogFiles);

                var logFiles = directory.GetFiles("app-*.jsonl")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ToList();

                for (var index = 0; index < logFiles.Count; index++)
                {
                    if (index < maxFiles && logFiles[index].LastWriteTimeUtc >= cutoff)
                    {
                        continue;
                    }

                    TryDelete(logFiles[index]);
                }

                var crashes = directory.GetFiles("crash-*.json")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ToList();
                var maxCrashes = Math.Max(1, _options.MaxCrashFiles);
                for (var index = 0; index < crashes.Count; index++)
                {
                    if (index < maxCrashes && crashes[index].LastWriteTimeUtc >= cutoff)
                    {
                        continue;
                    }

                    TryDelete(crashes[index]);
                }
            }
            catch
            {
                // Cleanup is best effort.
            }
        }

        private static void TryDelete(FileInfo file)
        {
            try
            {
                file.Delete();
            }
            catch
            {
                // File may still be open on some platforms.
            }
        }

        private static async IAsyncEnumerable<LogRecord> ReadFileAsync(
            string path,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            FileStream? stream = null;
            try
            {
                stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
            }
            catch
            {
                yield break;
            }

            using (stream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    LogRecord? record = null;
                    try
                    {
                        record = JsonSerializer.Deserialize<LogRecord>(line, DiagnosticsJson.Compact);
                    }
                    catch
                    {
                        // Skip a torn line (for example after a crash).
                    }

                    if (record != null && DiagnosticsOptions.IsSupportedSchemaVersion(record.Schema))
                    {
                        yield return record;
                    }
                }
            }
        }
    }
}
