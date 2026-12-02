using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Packs logs, crashes and feedback into one ZIP that the user can share and
    /// later feed to the digest tool.
    /// </summary>
    public static class DiagnosticsExporter
    {
        public static async Task<string> ExportFeedbackAsync(
            DiagnosticsOptions options,
            FeedbackRecord record,
            string? contextJson,
            string? logSnapshot,
            IReadOnlyList<ScreenshotAttachment>? screenshots,
            Redactor redactor,
            CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (redactor == null)
            {
                throw new ArgumentNullException(nameof(redactor));
            }

            Directory.CreateDirectory(options.ExportsDirectory);

            var safeId = new string(record.Id.Where(char.IsLetterOrDigit).Take(64).ToArray());
            if (safeId.Length == 0)
            {
                safeId = Guid.NewGuid().ToString("N");
            }

            var tempDirectory = Path.Combine(Path.GetTempPath(), $"finai-feedback-{Guid.NewGuid():N}");
            var attachmentDirectory = Path.Combine(tempDirectory, "attachments", safeId);
            var zipPath = Path.Combine(
                options.ExportsDirectory,
                $"feedback-{safeId}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");

            Directory.CreateDirectory(tempDirectory);
            try
            {
                var exportedScreenshots = new List<FeedbackScreenshot>();
                if (screenshots is { Count: > 0 })
                {
                    var screenshotsDirectory = Path.Combine(attachmentDirectory, "screenshots");
                    Directory.CreateDirectory(screenshotsDirectory);

                    for (var index = 0; index < screenshots.Count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var screenshot = screenshots[index];
                        var contentType = ScreenshotRules.ResolveContentType(
                            screenshot.ContentType,
                            screenshot.FileName);
                        if (contentType == null ||
                            !ScreenshotRules.HasValidImageSignature(screenshot.Content, contentType))
                        {
                            throw new InvalidDataException("A feedback screenshot is missing or invalid.");
                        }

                        var fileName = $"screenshot-{index + 1}{ScreenshotRules.GetExtension(contentType)}";
                        await File.WriteAllBytesAsync(
                            Path.Combine(screenshotsDirectory, fileName),
                            screenshot.Content,
                            cancellationToken).ConfigureAwait(false);

                        exportedScreenshots.Add(new FeedbackScreenshot
                        {
                            FileName = fileName,
                            ContentType = contentType,
                            SizeBytes = screenshot.Content.LongLength
                        });
                    }
                }

                var hasDiagnosticAttachment = !string.IsNullOrWhiteSpace(contextJson) ||
                                              !string.IsNullOrWhiteSpace(logSnapshot);
                var hasAttachment = hasDiagnosticAttachment || exportedScreenshots.Count > 0;
                var exportedRecord = CopyForExport(
                    record,
                    redactor,
                    hasAttachment ? $"attachments/{safeId}" : null,
                    exportedScreenshots);

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "feedback.json"),
                    JsonSerializer.Serialize(exportedRecord, DiagnosticsJson.Indented),
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(contextJson))
                {
                    Directory.CreateDirectory(attachmentDirectory);
                    await File.WriteAllTextAsync(
                        Path.Combine(attachmentDirectory, "context.json"),
                        redactor.RedactJson(contextJson),
                        Encoding.UTF8,
                        cancellationToken).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(logSnapshot))
                {
                    Directory.CreateDirectory(attachmentDirectory);
                    var redactedLines = logSnapshot
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(line => redactor.RedactJson(line));
                    await File.WriteAllTextAsync(
                        Path.Combine(attachmentDirectory, "logs.jsonl"),
                        string.Join("\n", redactedLines),
                        Encoding.UTF8,
                        cancellationToken).ConfigureAwait(false);
                }

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "README.txt"),
                    BuildFeedbackReadme(exportedScreenshots.Count, hasDiagnosticAttachment),
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                ZipFile.CreateFromDirectory(
                    tempDirectory,
                    zipPath,
                    CompressionLevel.Optimal,
                    includeBaseDirectory: false);

                return zipPath;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDirectory))
                    {
                        Directory.Delete(tempDirectory, recursive: true);
                    }
                }
                catch
                {
                    // Best effort cleanup of the temporary export folder.
                }
            }
        }

        public static async Task<string> ExportAsync(
            DiagnosticsOptions options,
            IAppStoragePaths paths,
            CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            Directory.CreateDirectory(options.ExportsDirectory);

            var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            var zipPath = Path.Combine(options.ExportsDirectory, $"diagnostics-{stamp}.zip");
            var tempDirectory = Path.Combine(
                Path.GetTempPath(),
                $"finai-diagnostics-{Guid.NewGuid():N}");

            Directory.CreateDirectory(tempDirectory);

            try
            {
                CopyDirectory(options.LogsDirectory, Path.Combine(tempDirectory, "logs"), "*.jsonl", "*.json");
                CopyDirectory(
                    options.FeedbackDirectory,
                    Path.Combine(tempDirectory, "feedback"),
                    "*.jsonl",
                    "*.json",
                    "*.png",
                    "*.jpg",
                    "*.jpeg",
                    "*.webp",
                    "*.gif");

                var logCount = CountFiles(Path.Combine(tempDirectory, "logs"), "*.jsonl");
                var crashCount = CountFiles(Path.Combine(tempDirectory, "logs"), "crash-*.json");
                var feedbackCount = CountFiles(Path.Combine(tempDirectory, "feedback"), "feedback.jsonl");
                var screenshotCount = CountFilesRecursive(Path.Combine(tempDirectory, "feedback"), "*.png") +
                                      CountFilesRecursive(Path.Combine(tempDirectory, "feedback"), "*.jpg") +
                                      CountFilesRecursive(Path.Combine(tempDirectory, "feedback"), "*.jpeg") +
                                      CountFilesRecursive(Path.Combine(tempDirectory, "feedback"), "*.webp") +
                                      CountFilesRecursive(Path.Combine(tempDirectory, "feedback"), "*.gif");

                var manifest = new
                {
                    schema = DiagnosticsOptions.CurrentSchemaVersion,
                    exportedAt = DateTimeOffset.UtcNow,
                    appVersion = paths.AppVersion,
                    platform = paths.Platform,
                    privacyMode = options.PrivacyMode.ToString().ToLowerInvariant(),
                    logFiles = logCount,
                    crashFiles = crashCount,
                    feedbackFiles = feedbackCount,
                    screenshotFiles = screenshotCount
                };

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "manifest.json"),
                    JsonSerializer.Serialize(manifest, DiagnosticsJson.Indented),
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "README.md"),
                    Readme,
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                if (File.Exists(zipPath))
                {
                    File.Delete(zipPath);
                }

                ZipFile.CreateFromDirectory(
                    tempDirectory,
                    zipPath,
                    CompressionLevel.Optimal,
                    includeBaseDirectory: false);

                return zipPath;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDirectory))
                    {
                        Directory.Delete(tempDirectory, recursive: true);
                    }
                }
                catch
                {
                    // Best effort.
                }
            }
        }

        private static void CopyDirectory(string source, string destination, params string[] patterns)
        {
            if (!Directory.Exists(source))
            {
                return;
            }

            Directory.CreateDirectory(destination);

            foreach (var pattern in patterns)
            {
                foreach (var file in Directory.GetFiles(source, pattern))
                {
                    File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
                }
            }

            foreach (var directory in Directory.GetDirectories(source))
            {
                CopyDirectory(
                    directory,
                    Path.Combine(destination, Path.GetFileName(directory)),
                    patterns);
            }
        }

        private static FeedbackRecord CopyForExport(
            FeedbackRecord record,
            Redactor redactor,
            string? attachmentPath,
            List<FeedbackScreenshot> screenshots) =>
            new()
            {
                Schema = record.Schema,
                Id = record.Id,
                CreatedAt = record.CreatedAt,
                Type = record.Type,
                Rating = record.Rating,
                Message = record.Message,
                Expected = record.Expected,
                Contact = record.Contact,
                Screen = redactor.RedactText(record.Screen),
                Platform = record.Platform,
                AppVersion = record.AppVersion,
                SessionId = record.SessionId,
                CorrelationId = record.CorrelationId,
                DiagnosticsAttached = record.DiagnosticsAttached,
                PrivacyMode = record.PrivacyMode,
                AttachmentPath = attachmentPath,
                Screenshots = screenshots.Count > 0 ? screenshots : null,
                Context = redactor.RedactDictionary(record.Context)
            };

        private static string BuildFeedbackReadme(int screenshotCount, bool hasAttachment) =>
            $"FinApp single feedback export{Environment.NewLine}" +
            $"Only one selected feedback record is included.{Environment.NewLine}" +
            $"Diagnostic attachment included: {hasAttachment}.{Environment.NewLine}" +
            $"Screenshots included: {screenshotCount}.{Environment.NewLine}" +
            $"Screenshots are stored as selected and are not redacted. Review them before sharing.{Environment.NewLine}" +
            $"This archive is created locally and is not uploaded automatically.{Environment.NewLine}";

        private static int CountFiles(string directory, string pattern) =>
            Directory.Exists(directory) ? Directory.GetFiles(directory, pattern).Length : 0;

        private static int CountFilesRecursive(string directory, string pattern)
        {
            if (!Directory.Exists(directory))
            {
                return 0;
            }

            return Directory.GetFiles(directory, pattern, SearchOption.AllDirectories).Length;
        }

        private const string Readme = @"FinApp diagnostics export
=========================

This archive is produced locally by the application. It is never uploaded
automatically.

Contents
--------
- logs/app-*.jsonl          Structured log, one JSON object per line.
- logs/crash-*.json        Unhandled exceptions, one file per crash.
- feedback/feedback.jsonl  User feedback, one JSON object per line.
- feedback/attachments/    Snapshot of logs and breadcrumbs attached to a report.
- feedback/attachments/*/screenshots/
                            Images attached by the user. Stored as-is and NOT redacted.
- manifest.json            Export metadata (version, platform, privacy mode).

Schema
------
Every JSON object has a ""schema"" field. Current version: 1.

Credentials and personally identifiable information are removed from text and
structured logs before writing. In ""diagnostic"" privacy mode amounts, MCC and
bank data are kept to make financial bugs reproducible. In ""strict"" mode those
fields are removed too.

Screenshots are saved exactly as the user selected them. They cannot be redacted
automatically, so review every image before sharing the archive.

How to analyse
--------------
Run the digest tool to turn this archive into a compact Markdown summary:

  dotnet run --project Tools/DiagnosticsDigest -- <this-folder-or-zip> --out digest.md

Then follow docs/AI_FEEDBACK_ANALYSIS.md.
";
    }
}
