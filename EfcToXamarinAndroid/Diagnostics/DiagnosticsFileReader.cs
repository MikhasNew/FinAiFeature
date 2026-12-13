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
            if (Directory.Exists(logsDirectory))
            {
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
                        if (record != null && DiagnosticsOptions.IsSupportedSchemaVersion(record.Schema))
                        {
                            result.Add(record);
                        }
                    }
                    catch
                    {
                        // Ignore malformed crash files.
                    }
                }
            }

            // Single-feedback layout: attachments/<id>/logs.jsonl at the archive root.
            var attachmentsDirectory = Path.Combine(rootDirectory, "attachments");
            if (Directory.Exists(attachmentsDirectory))
            {
                foreach (var file in Directory.GetFiles(attachmentsDirectory, "logs.jsonl", SearchOption.AllDirectories))
                {
                    result.AddRange(await ReadJsonLinesAsync<LogRecord>(file, cancellationToken)
                        .ConfigureAwait(false));
                }
            }

            return result;
        }

        public static async Task<List<FeedbackRecord>> ReadFeedbackAsync(
            string rootDirectory,
            CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(rootDirectory, "feedback", "feedback.jsonl");
            if (File.Exists(path))
            {
                return await ReadJsonLinesAsync<FeedbackRecord>(path, cancellationToken).ConfigureAwait(false);
            }

            // Single-feedback layout: feedback.json at the archive root.
            var singlePath = Path.Combine(rootDirectory, "feedback.json");
            if (File.Exists(singlePath))
            {
                var json = await File.ReadAllTextAsync(singlePath, cancellationToken).ConfigureAwait(false);
                try
                {
                    var record = JsonSerializer.Deserialize<FeedbackRecord>(json, DiagnosticsJson.Indented)
                                 ?? JsonSerializer.Deserialize<FeedbackRecord>(json, DiagnosticsJson.Compact);
                    if (record != null && DiagnosticsOptions.IsSupportedSchemaVersion(record.Schema))
                    {
                        return new List<FeedbackRecord> { record };
                    }

                    if (record != null)
                    {
                        throw new InvalidDataException(
                            $"Single feedback file '{singlePath}' has unsupported schema {record.Schema}; cannot build a digest from this archive.");
                    }
                }
                catch (Exception exception)
                {
                    throw new InvalidDataException(
                        $"Single feedback file '{singlePath}' is not valid JSON; cannot build a digest from this archive.",
                        exception);
                }

                throw new InvalidDataException(
                    $"Single feedback file '{singlePath}' could not be parsed; cannot build a digest from this archive.");
            }

            return new List<FeedbackRecord>();
        }

        public static async Task<string?> ReadManifestPrivacyModeAsync(
            string rootDirectory,
            CancellationToken cancellationToken = default)
        {
            var manifestPath = Path.Combine(rootDirectory, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                return null;
            }

            try
            {
                var json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                using var document = JsonDocument.Parse(json);
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (string.Equals(property.Name, "privacyMode", StringComparison.OrdinalIgnoreCase) &&
                        property.Value.ValueKind == JsonValueKind.String)
                    {
                        var value = property.Value.GetString();
                        return string.IsNullOrWhiteSpace(value) ? null : value;
                    }
                }
            }
            catch
            {
                // A malformed manifest is not fatal; fall back to feedback records.
            }

            return null;
        }

        private static bool IsSupported<T>(T item) => item switch
        {
            LogRecord log => DiagnosticsOptions.IsSupportedSchemaVersion(log.Schema),
            FeedbackRecord feedback => DiagnosticsOptions.IsSupportedSchemaVersion(feedback.Schema),
            _ => true
        };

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
                        if (item != null && IsSupported(item))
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
