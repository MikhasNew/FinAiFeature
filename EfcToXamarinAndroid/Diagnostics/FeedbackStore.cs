using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Append-only storage for user feedback. Lives outside the finance database so
    /// that a database hard reset never destroys reports.
    /// </summary>
    public sealed class FeedbackStore
    {
        private readonly DiagnosticsOptions _options;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public FeedbackStore(DiagnosticsOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public string FilePath => Path.Combine(_options.FeedbackDirectory, "feedback.jsonl");

        public async Task AppendAsync(FeedbackRecord record, CancellationToken cancellationToken = default)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Directory.CreateDirectory(_options.FeedbackDirectory);
                var json = JsonSerializer.Serialize(record, DiagnosticsJson.Compact);
                await File.AppendAllTextAsync(FilePath, json + "\n", Encoding.UTF8, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<IReadOnlyList<FeedbackRecord>> ReadAllAsync(
            CancellationToken cancellationToken = default)
        {
            var result = new List<FeedbackRecord>();
            if (!File.Exists(FilePath))
            {
                return result;
            }

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var stream = new FileStream(
                    FilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);

                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    try
                    {
                        var record = JsonSerializer.Deserialize<FeedbackRecord>(line, DiagnosticsJson.Compact);
                        if (record != null && DiagnosticsOptions.IsSupportedSchemaVersion(record.Schema))
                        {
                            result.Add(record);
                        }
                    }
                    catch
                    {
                        // Skip malformed lines, keep the rest.
                    }
                }
            }
            catch
            {
                // Return whatever was read.
            }
            finally
            {
                _lock.Release();
            }

            return result;
        }

        /// <summary>
        /// Persists the diagnostics snapshot attached to a feedback record and returns
        /// the path relative to the feedback folder.
        /// </summary>
        public async Task<string> SaveAttachmentAsync(
            FeedbackRecord record,
            string contextJson,
            string? logSnapshot,
            CancellationToken cancellationToken = default)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            var directory = EnsureUnderFeedbackDirectory(
                Path.Combine(_options.FeedbackDirectory, "attachments", SafeIdSegment(record.Id)));
            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Directory.CreateDirectory(directory);

                await File.WriteAllTextAsync(
                    Path.Combine(directory, "context.json"),
                    contextJson,
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(logSnapshot))
                {
                    await File.WriteAllTextAsync(
                        Path.Combine(directory, "logs.jsonl"),
                        logSnapshot,
                        Encoding.UTF8,
                        cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                _lock.Release();
            }

            return $"attachments/{record.Id}";
        }

        /// <summary>Best-effort removal of a partially saved attachment folder.</summary>
        public void DeleteAttachmentFolder(FeedbackRecord record)
        {
            try
            {
                if (record == null || string.IsNullOrWhiteSpace(record.Id))
                {
                    return;
                }

                var directory = Path.GetFullPath(
                    Path.Combine(_options.FeedbackDirectory, "attachments", SafeIdSegment(record.Id)));
                if (!IsUnderFeedbackDirectory(directory))
                {
                    return;
                }

                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch
            {
                // Best effort cleanup.
            }
        }

        /// <summary>
        /// Stores screenshots in a subfolder of the record attachment directory and
        /// returns the metadata that is written to <c>feedback.jsonl</c>.
        /// </summary>
        public async Task<IReadOnlyList<FeedbackScreenshot>> SaveScreenshotsAsync(
            FeedbackRecord record,
            IReadOnlyList<ScreenshotAttachment> screenshots,
            CancellationToken cancellationToken = default)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (screenshots == null || screenshots.Count == 0)
            {
                return Array.Empty<FeedbackScreenshot>();
            }

            var directory = EnsureUnderFeedbackDirectory(Path.Combine(
                _options.FeedbackDirectory,
                "attachments",
                SafeIdSegment(record.Id),
                "screenshots"));

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Directory.CreateDirectory(directory);

                var saved = new List<FeedbackScreenshot>(screenshots.Count);
                for (var index = 0; index < screenshots.Count; index++)
                {
                    var screenshot = screenshots[index];
                    var contentType = ScreenshotRules.ResolveContentType(
                        screenshot.ContentType,
                        screenshot.FileName);
                    if (contentType == null)
                    {
                        throw new ArgumentException("Unsupported screenshot format.", nameof(screenshots));
                    }

                    var fileName = $"screenshot-{index + 1}{ScreenshotRules.GetExtension(contentType)}";
                    var path = Path.Combine(directory, fileName);
                    await File.WriteAllBytesAsync(path, screenshot.Content, cancellationToken)
                        .ConfigureAwait(false);

                    saved.Add(new FeedbackScreenshot
                    {
                        FileName = fileName,
                        ContentType = contentType,
                        SizeBytes = screenshot.Content.LongLength
                    });
                }

                return saved;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task ClearAsync(CancellationToken cancellationToken = default)
        {
            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }

                var attachments = Path.Combine(_options.FeedbackDirectory, "attachments");
                if (Directory.Exists(attachments))
                {
                    Directory.Delete(attachments, recursive: true);
                }
            }
            catch
            {
                // Best effort.
            }
            finally
            {
                _lock.Release();
            }
        }

        public string? GetAttachmentDirectory(FeedbackRecord record)
        {
            if (string.IsNullOrEmpty(record.AttachmentPath))
            {
                return null;
            }

            var normalized = record.AttachmentPath.Replace('/', Path.DirectorySeparatorChar);
            var path = Path.GetFullPath(Path.Combine(_options.FeedbackDirectory, normalized));
            if (!IsUnderFeedbackDirectory(path))
            {
                return null;
            }

            return Directory.Exists(path) ? path : null;
        }

        public async Task<string?> ReadAttachmentAsync(
            FeedbackRecord record,
            string fileName,
            CancellationToken cancellationToken = default)
        {
            var directory = GetAttachmentDirectory(record);
            if (directory == null)
            {
                return null;
            }

            var safeFileName = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(safeFileName))
            {
                return null;
            }

            var path = Path.GetFullPath(Path.Combine(directory, safeFileName));
            if (!IsUnderFeedbackDirectory(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        public async Task<byte[]?> ReadScreenshotAsync(
            FeedbackRecord record,
            FeedbackScreenshot screenshot,
            CancellationToken cancellationToken = default)
        {
            if (screenshot == null || string.IsNullOrWhiteSpace(screenshot.FileName))
            {
                return null;
            }

            var directory = GetScreenshotDirectory(record);
            if (directory == null)
            {
                return null;
            }

            var safeName = Path.GetFileName(screenshot.FileName);
            if (string.IsNullOrWhiteSpace(safeName))
            {
                return null;
            }

            var path = Path.GetFullPath(Path.Combine(directory, safeName));
            if (!IsUnderFeedbackDirectory(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        public string? GetScreenshotDirectory(FeedbackRecord record)
        {
            var directory = GetAttachmentDirectory(record);
            if (directory == null)
            {
                return null;
            }

            var screenshots = Path.Combine(directory, "screenshots");
            return Directory.Exists(screenshots) ? screenshots : null;
        }

        public IEnumerable<string> ListAttachmentFiles(FeedbackRecord record)
        {
            var directory = GetAttachmentDirectory(record);
            if (directory == null)
            {
                return Array.Empty<string>();
            }

            try
            {
                return Directory.GetFiles(directory)
                    .Select(Path.GetFileName)
                    .Where(name => name != null)
                    .Select(name => name!)
                    .ToList();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static string SafeIdSegment(string? id)
        {
            if (string.IsNullOrWhiteSpace(id) ||
                id.IndexOfAny(new[] { '/', '\\' }) >= 0 ||
                string.Equals(id, "..", StringComparison.Ordinal) ||
                string.Equals(id, ".", StringComparison.Ordinal))
            {
                throw new ArgumentException("Invalid feedback record id.", nameof(id));
            }

            var safe = Path.GetFileName(id.Trim());
            if (string.IsNullOrWhiteSpace(safe) || safe != id.Trim())
            {
                throw new ArgumentException("Invalid feedback record id.", nameof(id));
            }

            return safe;
        }

        private bool IsUnderFeedbackDirectory(string fullPath)
        {
            var basePath = Path.GetFullPath(_options.FeedbackDirectory);
            if (!basePath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                !basePath.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                basePath += Path.DirectorySeparatorChar;
            }

            return fullPath.StartsWith(basePath, StringComparison.OrdinalIgnoreCase);
        }

        private string EnsureUnderFeedbackDirectory(string path)
        {
            var fullPath = Path.GetFullPath(path);
            if (!IsUnderFeedbackDirectory(fullPath))
            {
                throw new ArgumentException("Path escapes the feedback directory.", nameof(path));
            }

            return fullPath;
        }
    }
}
