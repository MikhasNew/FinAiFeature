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
                        if (contentType == null || screenshot.Content == null ||
                            !ScreenshotRules.HasValidImageSignature(screenshot.Content, contentType))
                        {
                            // Skip a bad screenshot instead of failing the whole export.
                            continue;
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

                // Defense in depth: diagnostics are exported only when the record
                // actually attached them, even if a stale snapshot lingers on disk.
                var effectiveContextJson = record.DiagnosticsAttached ? contextJson : null;
                var effectiveLogSnapshot = record.DiagnosticsAttached ? logSnapshot : null;
                var hasDiagnosticAttachment = !string.IsNullOrWhiteSpace(effectiveContextJson) ||
                                              !string.IsNullOrWhiteSpace(effectiveLogSnapshot);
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

                if (!string.IsNullOrWhiteSpace(effectiveContextJson))
                {
                    Directory.CreateDirectory(attachmentDirectory);
                    string redactedContext;
                    try
                    {
                        redactedContext = redactor.RedactJson(effectiveContextJson);
                    }
                    catch
                    {
                        redactedContext = "{\"message\":\"" + Redactor.Placeholder + "\"}";
                    }

                    await File.WriteAllTextAsync(
                        Path.Combine(attachmentDirectory, "context.json"),
                        redactedContext,
                        Encoding.UTF8,
                        cancellationToken).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(effectiveLogSnapshot))
                {
                    Directory.CreateDirectory(attachmentDirectory);
                    var redactedLines = new List<string>();
                    foreach (var line in effectiveLogSnapshot.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            redactedLines.Add(redactor.RedactJson(line));
                        }
                        catch
                        {
                            // Skip a corrupt line instead of failing the whole export.
                        }
                    }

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
            var zipPath = Path.Combine(options.ExportsDirectory, $"diagnostics-{stamp}-{Guid.NewGuid():N}.zip");
            var tempDirectory = Path.Combine(
                Path.GetTempPath(),
                $"finai-diagnostics-{Guid.NewGuid():N}");

            Directory.CreateDirectory(tempDirectory);

            try
            {
                // Re-redact with the current privacy mode so the manifest mode is
                // honest for the exported content, even for files collected earlier
                // under a looser mode. Corrupt lines are replaced, not fatal.
                var exportRedactor = new Redactor(options.PrivacyMode);
                await CopyDirectoryRedactedAsync(options.LogsDirectory, Path.Combine(tempDirectory, "logs"), exportRedactor, cancellationToken).ConfigureAwait(false);
                await CopyDirectoryRedactedAsync(options.FeedbackDirectory, Path.Combine(tempDirectory, "feedback"), exportRedactor, cancellationToken).ConfigureAwait(false);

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

                PruneOldExports(options);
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

        /// <summary>Keeps only the newest MaxExportFiles export ZIPs (tier-3 retention cap).</summary>
        private static void PruneOldExports(DiagnosticsOptions options)
        {
            try
            {
                var max = Math.Max(1, options.MaxExportFiles);
                var exports = new DirectoryInfo(options.ExportsDirectory)
                    .GetFiles("diagnostics-*.zip")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToList();
                foreach (var file in exports.Skip(max))
                {
                    try { file.Delete(); } catch { }
                }
            }
            catch { /* best effort */ }
        }

        private const string CorruptLinePlaceholder = "{\"level\":\"Warning\",\"message\":\"[redacted]\"}";

        private static readonly HashSet<string> ExportableExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jsonl", ".json", ".png", ".jpg", ".jpeg", ".webp", ".gif"
        };

        private static async Task CopyDirectoryRedactedAsync(
            string source,
            string destination,
            Redactor redactor,
            CancellationToken cancellationToken)
        {
            if (!Directory.Exists(source))
            {
                return;
            }

            Directory.CreateDirectory(destination);

            foreach (var file in Directory.GetFiles(source))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var extension = Path.GetExtension(file);
                if (!ExportableExtensions.Contains(extension))
                {
                    continue;
                }

                var target = Path.Combine(destination, Path.GetFileName(file));
                if (string.Equals(extension, ".jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    await CopyJsonLinesRedactedAsync(file, target, redactor, cancellationToken).ConfigureAwait(false);
                }
                else if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
                {
                    await CopyJsonRedactedAsync(file, target, redactor, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    File.Copy(file, target, overwrite: true);
                }
            }

            foreach (var directory in Directory.GetDirectories(source))
            {
                await CopyDirectoryRedactedAsync(
                    directory,
                    Path.Combine(destination, Path.GetFileName(directory)),
                    redactor,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        private static async Task CopyJsonLinesRedactedAsync(
            string source,
            string target,
            Redactor redactor,
            CancellationToken cancellationToken)
        {
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(input, Encoding.UTF8);
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(output, Encoding.UTF8);

            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)) != null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                string redacted;
                try
                {
                    redacted = redactor.RedactJson(line);
                }
                catch
                {
                    redacted = CorruptLinePlaceholder;
                }

                // RedactJson pretty-prints; collapse to one line for JSONL.
                redacted = string.Join(" ", redacted.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                await writer.WriteLineAsync(redacted.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        private static async Task CopyJsonRedactedAsync(
            string source,
            string target,
            Redactor redactor,
            CancellationToken cancellationToken)
        {
            var json = await File.ReadAllTextAsync(source, cancellationToken).ConfigureAwait(false);
            string redacted;
            try
            {
                redacted = string.IsNullOrWhiteSpace(json)
                    ? "{\"message\":\"" + Redactor.Placeholder + "\"}"
                    : redactor.RedactJson(json);
            }
            catch
            {
                redacted = "{\"message\":\"" + Redactor.Placeholder + "\"}";
            }

            await File.WriteAllTextAsync(target, redacted, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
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
                // One explicit policy: user free text (message/expected/contact) is
                // re-redacted with the current redactor at export time, like every
                // other exported field, so legacy records cannot leak secrets.
                Message = redactor.RedactText(record.Message) ?? string.Empty,
                Expected = redactor.RedactText(record.Expected),
                Contact = redactor.RedactText(record.Contact),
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
