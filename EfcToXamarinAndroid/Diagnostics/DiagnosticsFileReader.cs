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
    /// Read-only access to an on-disk diagnostics folder (live app data or an
    /// unzipped export). Used by export and digest tooling.
    /// </summary>
    internal static class DiagnosticsFileReader
    {
        public static async Task<List<LogRecord>> ReadLogsAsync(
            string rootDirectory,
            CancellationToken cancellationToken = default)
        {
            var result = new List<LogRecord>();
            var logsDirectory = Path.Combine(rootDirectory, "logs");
            if (!Directory.Exists(logsDirectory))
            {
                return result;
            }

            foreach (var file in Directory.GetFiles(logsDirectory, "app-*.jsonl"))
            {
                result.AddRange(await ReadJsonLinesAsync<LogRecord>(file, cancellationToken)
                    .ConfigureAwait(false));
            }

            foreach (var file in Directory.GetFiles(logsDirectory, "crash-*.json"))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
                    var record = JsonSerializer.Deserialize<LogRecord>(json, DiagnosticsJson.Indented);
                    if (record != null)
                    {
                        result.Add(record);
                    }
                }
                catch
                {
                    // Ignore malformed crash files.
                }
            }

            return result;
        }

        public static async Task<List<FeedbackRecord>> ReadFeedbackAsync(
            string rootDirectory,
            CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(rootDirectory, "feedback", "feedback.jsonl");
            return await ReadJsonLinesAsync<FeedbackRecord>(path, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<List<T>> ReadJsonLinesAsync<T>(
            string path,
            CancellationToken cancellationToken)
        {
            var result = new List<T>();
            if (!File.Exists(path))
            {
                return result;
            }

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
                return result;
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

                    try
                    {
                        var item = JsonSerializer.Deserialize<T>(line, DiagnosticsJson.Compact);
                        if (item != null)
                        {
                            result.Add(item);
                        }
                    }
                    catch
                    {
                        // Skip torn or malformed lines.
                    }
                }
            }

            return result;
        }
    }
}
