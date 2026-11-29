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
                CopyDirectory(options.FeedbackDirectory, Path.Combine(tempDirectory, "feedback"), "*.jsonl", "*.json");

                var logCount = CountFiles(Path.Combine(tempDirectory, "logs"), "*.jsonl");
                var crashCount = CountFiles(Path.Combine(tempDirectory, "logs"), "crash-*.json");
                var feedbackCount = CountFiles(Path.Combine(tempDirectory, "feedback"), "feedback.jsonl");

                var manifest = new
                {
                    schema = DiagnosticsOptions.CurrentSchemaVersion,
                    exportedAt = DateTimeOffset.UtcNow,
                    appVersion = paths.AppVersion,
                    platform = paths.Platform,
                    privacyMode = options.PrivacyMode.ToString().ToLowerInvariant(),
                    logFiles = logCount,
                    crashFiles = crashCount,
                    feedbackFiles = feedbackCount
                };

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "manifest.json"),
                    JsonSerializer.Serialize(manifest, DiagnosticsJson.Indented),
                    Encoding.UTF8,
                    cancellationToken).ConfigureAwait(false);

                await File.WriteAllTextAsync(
                    Path.Combine(tempDirectory, "README.txt"),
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

        private static int CountFiles(string directory, string pattern) =>
            Directory.Exists(directory) ? Directory.GetFiles(directory, pattern).Length : 0;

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
- manifest.json            Export metadata (version, platform, privacy mode).

Schema
------
Every JSON object has a ""schema"" field. Current version: 1.

Credentials and personally identifiable information are removed before writing.
In ""diagnostic"" privacy mode amounts, MCC and bank data are kept to make
financial bugs reproducible. In ""strict"" mode those fields are removed too.

How to analyse
--------------
Run the digest tool to turn this archive into a compact Markdown summary:

  dotnet run --project Tools/DiagnosticsDigest -- <this-folder-or-zip> --out digest.md

Then follow docs/AI_FEEDBACK_ANALYSIS.md.
";
    }
}
