using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Turns raw diagnostics into a compact Markdown digest that fits into an LLM
    /// context window: grouped errors, representative samples and user feedback.
    /// </summary>
    public static class DiagnosticsDigestBuilder
    {
        public static async Task<string> BuildAsync(
            string rootDirectory,
            int maxChars = 60000,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
            {
                throw new ArgumentException("A diagnostics folder or ZIP path is required.", nameof(rootDirectory));
            }

            var workingDirectory = rootDirectory;
            string? temporaryDirectory = null;

            try
            {
                if (File.Exists(rootDirectory) &&
                    string.Equals(Path.GetExtension(rootDirectory), ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    temporaryDirectory = Path.Combine(
                        Path.GetTempPath(),
                        $"finai-digest-{Guid.NewGuid():N}");
                    Directory.CreateDirectory(temporaryDirectory);
                    ExtractZipSafely(rootDirectory, temporaryDirectory);
                    workingDirectory = temporaryDirectory;
                }

                if (!Directory.Exists(workingDirectory))
                {
                    throw new DirectoryNotFoundException($"Diagnostics folder not found: {workingDirectory}");
                }

                var logs = await DiagnosticsFileReader
                    .ReadLogsAsync(workingDirectory, cancellationToken)
                    .ConfigureAwait(false);
                var feedback = await DiagnosticsFileReader
                    .ReadFeedbackAsync(workingDirectory, cancellationToken)
                    .ConfigureAwait(false);
                var manifestPrivacyMode = await DiagnosticsFileReader
                    .ReadManifestPrivacyModeAsync(workingDirectory, cancellationToken)
                    .ConfigureAwait(false);

                var markdown = Build(logs, feedback, privacyModeOverride: manifestPrivacyMode);
                return Truncate(markdown, maxChars);
            }
            finally
            {
                if (temporaryDirectory != null)
                {
                    try
                    {
                        Directory.Delete(temporaryDirectory, recursive: true);
                    }
                    catch
                    {
                        // Best effort.
                    }
                }
            }
        }

        public static string Build(
            IReadOnlyList<LogRecord> logs,
            IReadOnlyList<FeedbackRecord> feedback,
            int maxErrorGroups = 20,
            string? privacyModeOverride = null)
        {
            logs ??= Array.Empty<LogRecord>();
            feedback ??= Array.Empty<FeedbackRecord>();

            var errors = logs
                .Where(IsError)
                .OrderBy(record => record.Ts)
                .ToList();

            var firstTimestamp = logs.Count > 0 ? logs.Min(record => record.Ts) : (DateTimeOffset?)null;
            var lastTimestamp = logs.Count > 0 ? logs.Max(record => record.Ts) : (DateTimeOffset?)null;
            var platform = logs.Select(record => record.Platform).FirstOrDefault(value => !string.IsNullOrEmpty(value));
            var appVersion = logs.Select(record => record.AppVersion).FirstOrDefault(value => !string.IsNullOrEmpty(value));
            var privacyMode = !string.IsNullOrWhiteSpace(privacyModeOverride)
                ? privacyModeOverride
                : feedback
                    .Select(record => record.PrivacyMode)
                    .FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "see manifest";

            var builder = new StringBuilder();
            builder.AppendLine("# FinApp diagnostics digest");
            builder.AppendLine();
            builder.AppendLine($"- Generated: {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC");
            builder.AppendLine($"- App: {appVersion ?? "unknown"} ({platform ?? "unknown"})");
            builder.AppendLine($"- Privacy mode: {privacyMode}");
            builder.AppendLine($"- Records: {logs.Count} logs, {errors.Count} errors, {feedback.Count} feedback entries");
            if (firstTimestamp.HasValue && lastTimestamp.HasValue)
            {
                builder.AppendLine($"- Period: {firstTimestamp.Value:yyyy-MM-dd HH:mm} .. {lastTimestamp.Value:yyyy-MM-dd HH:mm} UTC");
            }

            builder.AppendLine();
            builder.AppendLine("## Error groups");
            builder.AppendLine();

            if (errors.Count == 0)
            {
                builder.AppendLine("_No error records._");
                builder.AppendLine();
            }
            else
            {
                var groups = errors
                    .GroupBy(record => record.Fingerprint ?? record.Event ?? "unknown")
                    .OrderByDescending(group => group.Count())
                    .ThenByDescending(group => group.Max(record => record.Ts))
                    .Take(Math.Max(1, maxErrorGroups))
                    .ToList();

                var index = 1;
                foreach (var group in groups)
                {
                    var records = group.OrderBy(record => record.Ts).ToList();
                    var sample = records
                        .OrderByDescending(record => record.Exception != null)
                        .ThenByDescending(record => record.Ts)
                        .First();
                    var exception = sample.Exception;
                    var title = exception?.Type ?? sample.Event ?? "Unknown error";

                    builder.AppendLine($"### {index}. {title} — {records.Count} occurrence(s)");
                    builder.AppendLine();
                    builder.AppendLine($"- Fingerprint: `{group.Key}`");
                    builder.AppendLine($"- First seen: {records[0].Ts:yyyy-MM-dd HH:mm:ss} UTC");
                    builder.AppendLine($"- Last seen: {records[^1].Ts:yyyy-MM-dd HH:mm:ss} UTC");

                    var events = records
                        .Select(record => record.Event)
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .Distinct()
                        .Take(5)
                        .ToList();
                    if (events.Count > 0)
                    {
                        builder.AppendLine($"- Events: {string.Join(", ", events)}");
                    }

                    var screens = records
                        .Select(record => record.Screen)
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .Distinct()
                        .Take(5)
                        .ToList();
                    if (screens.Count > 0)
                    {
                        builder.AppendLine($"- Screens: {string.Join(", ", screens)}");
                    }

                    if (!string.IsNullOrWhiteSpace(sample.Message))
                    {
                        builder.AppendLine($"- Sample message: {Sanitize(sample.Message, 400)}");
                    }

                    if (exception?.Message != null && exception.Message != sample.Message)
                    {
                        builder.AppendLine($"- Exception message: {Sanitize(exception.Message, 400)}");
                    }

                    if (exception?.Stack is { Count: > 0 })
                    {
                        builder.AppendLine("- Stack (top frames):");
                        foreach (var frame in exception.Stack.Take(6))
                        {
                            builder.AppendLine($"  - {Sanitize(frame, 240)}");
                        }
                    }

                    if (sample.Breadcrumbs is { Count: > 0 })
                    {
                        builder.AppendLine("- Last actions before the sample:");
                        foreach (var breadcrumb in sample.Breadcrumbs.TakeLast(5))
                        {
                            builder.AppendLine($"  - {breadcrumb.Ts:HH:mm:ss} {Sanitize(breadcrumb.Action, 160)}");
                        }
                    }

                    if (sample.Context is { Count: > 0 })
                    {
                        builder.AppendLine($"- Context keys: {string.Join(", ", sample.Context.Keys)}");
                    }

                    builder.AppendLine();
                    index++;
                }
            }

            builder.AppendLine("## User feedback");
            builder.AppendLine();

            if (feedback.Count == 0)
            {
                builder.AppendLine("_No feedback entries._");
                builder.AppendLine();
            }
            else
            {
                foreach (var group in feedback
                             .GroupBy(record => string.IsNullOrWhiteSpace(record.Type) ? "other" : record.Type)
                             .OrderByDescending(group => group.Count()))
                {
                    builder.AppendLine($"### {group.Key} ({group.Count()})");
                    builder.AppendLine();

                    foreach (var record in group.OrderByDescending(item => item.CreatedAt).Take(50))
                    {
                        var rating = record.Rating.HasValue ? $" rating={record.Rating}/5" : string.Empty;
                        var attachment = record.DiagnosticsAttached ? "diagnostics attached" : "no diagnostics";
                        var contact = string.IsNullOrWhiteSpace(record.Contact) ? string.Empty : ", contact provided";
                        var screenshotCount = record.Screenshots is { Count: > 0 }
                            ? $", {record.Screenshots.Count} screenshot(s)"
                            : string.Empty;

                        builder.AppendLine(
                            $"- `{record.CreatedAt:yyyy-MM-dd HH:mm}` {record.Screen ?? "/"}{rating} ({attachment}{contact}{screenshotCount}) ref `{record.Id}`");
                        builder.AppendLine($"  - What happened: {Sanitize(record.Message, 600)}");

                        if (!string.IsNullOrWhiteSpace(record.Expected))
                        {
                            builder.AppendLine($"  - Expected: {Sanitize(record.Expected, 400)}");
                        }

                        if (record.Screenshots is { Count: > 0 })
                        {
                            builder.AppendLine(
                                $"  - Screenshots in archive (not redacted): {string.Join(", ", record.Screenshots.Select(item => item.FileName))}");
                        }
                    }

                    builder.AppendLine();
                }
            }

            builder.AppendLine("## How to use this digest");
            builder.AppendLine();
            builder.AppendLine("1. Ask the model to rank the problems by user impact and frequency.");
            builder.AppendLine("2. Ask for root-cause hypotheses per fingerprint, referencing the stack frames.");
            builder.AppendLine("3. Ask for a short, testable fix plan and the files that likely need changes.");
            builder.AppendLine("4. Ask which additional data would confirm or reject each hypothesis.");
            builder.AppendLine();
            builder.AppendLine("> Screenshots referenced above are binary files inside the export archive.");
            builder.AppendLine("> They are not redacted automatically, so inspect them manually before sharing.");
            builder.AppendLine();

            return builder.ToString();
        }

        private const int MaxZipEntries = 1000;
        private const long MaxZipEntryBytes = 50 * 1024 * 1024;
        private const long MaxZipTotalBytes = 100 * 1024 * 1024;

        private static void ExtractZipSafely(string zipPath, string destinationDirectory)
        {
            var destinationBase = Path.GetFullPath(destinationDirectory);
            if (!destinationBase.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                destinationBase += Path.DirectorySeparatorChar;
            }

            using var archive = ZipFile.OpenRead(zipPath);
            if (archive.Entries.Count > MaxZipEntries)
            {
                throw new InvalidDataException(
                    $"ZIP archive contains {archive.Entries.Count} entries; the limit is {MaxZipEntries}.");
            }

            long totalBytes = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.Length > MaxZipEntryBytes)
                {
                    throw new InvalidDataException(
                        $"ZIP entry '{entry.FullName}' decompresses to {entry.Length} bytes; the limit is {MaxZipEntryBytes}.");
                }

                var targetPath = Path.GetFullPath(Path.Combine(destinationBase, entry.FullName));
                if (!targetPath.StartsWith(destinationBase, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"ZIP entry '{entry.FullName}' escapes the destination folder.");
                }

                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(targetPath);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                using var entryStream = entry.Open();
                using var fileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[81920];
                long entryBytes = 0;
                int read;
                while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    entryBytes += read;
                    totalBytes += read;
                    if (entryBytes > MaxZipEntryBytes || totalBytes > MaxZipTotalBytes)
                    {
                        throw new InvalidDataException(
                            "ZIP decompressed size exceeds the digest extraction limits (50 MB per entry / 100 MB total).");
                    }

                    fileStream.Write(buffer, 0, read);
                }
            }
        }

        private static bool IsError(LogRecord record) =>
            string.Equals(record.Level, "Error", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(record.Level, "Fatal", StringComparison.OrdinalIgnoreCase);

        private static string Sanitize(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var singleLine = value
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Trim();

            return singleLine.Length <= maxLength
                ? singleLine
                : singleLine.Substring(0, maxLength) + "...";
        }

        private static string Truncate(string markdown, int maxChars)
        {
            if (maxChars <= 0 || markdown.Length <= maxChars)
            {
                return markdown;
            }

            var cut = markdown.Substring(0, Math.Max(0, maxChars - 200));
            var lastBreak = cut.LastIndexOf("\n\n", StringComparison.Ordinal);
            if (lastBreak > maxChars / 2)
            {
                cut = cut.Substring(0, lastBreak);
            }

            return cut +
                   $"\n\n> Digest truncated to {maxChars} characters. Re-run with a larger --max-chars to include the rest.\n";
        }
    }
}
