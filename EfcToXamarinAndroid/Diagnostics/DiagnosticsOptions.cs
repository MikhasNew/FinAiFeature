using System;
using System.IO;
using Microsoft.Extensions.Logging;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// How much structured data is allowed into diagnostics records.
    /// Credentials are always removed regardless of the mode.
    /// </summary>
    public enum PrivacyMode
    {
        /// <summary>Strict: removes financial fields as well as credentials and PII.</summary>
        Strict = 0,

        /// <summary>Diagnostic: keeps amounts, MCC and bank data, still removes credentials and PII.</summary>
        Diagnostic = 1
    }

    /// <summary>
    /// Configuration for the local diagnostics subsystem.
    /// </summary>
    public sealed class DiagnosticsOptions
    {
        public const int CurrentSchemaVersion = 1;

        /// <summary>Records with a higher (future) or invalid schema are skipped on read.</summary>
        internal static bool IsSupportedSchemaVersion(int schema) =>
            schema >= 1 && schema <= CurrentSchemaVersion;

        public bool Enabled { get; set; } = true;

        public PrivacyMode PrivacyMode { get; set; } = PrivacyMode.Diagnostic;

        /// <summary>Root folder for logs, feedback and exports. The host must point this to app-private storage.</summary>
        public string RootDirectory { get; set; } =
            Path.Combine(Path.GetTempPath(), "finai-diagnostics");

        /// <summary>Maximum number of log segment files kept on disk.</summary>
        public int MaxLogFiles { get; set; } = 7;

        /// <summary>Maximum number of crash files kept on disk (tier-3 retention cap).</summary>
        public int MaxCrashFiles { get; set; } = 20;

        /// <summary>Maximum number of diagnostic export ZIPs kept on disk (tier-3 retention cap).</summary>
        public int MaxExportFiles { get; set; } = 5;

        /// <summary>Log files older than this are deleted during rotation.</summary>
        public int RetentionDays { get; set; } = 14;

        /// <summary>Soft size limit for one log segment.</summary>
        public long MaxLogFileBytes { get; set; } = 2 * 1024 * 1024;

        public int MaxMessageLength { get; set; } = 2000;

        public int MaxStackFrames { get; set; } = 40;

        public int MaxBreadcrumbs { get; set; } = 30;

        /// <summary>Hard cap for a single serialized log record.</summary>
        public int MaxRecordBytes { get; set; } = 64 * 1024;

        /// <summary>Maximum number of screenshots a user may attach to one feedback record.</summary>
        public int MaxFeedbackScreenshots { get; set; } = 3;

        /// <summary>Maximum size of one attached screenshot.</summary>
        public long MaxScreenshotBytes { get; set; } = 5 * 1024 * 1024;

        /// <summary>Maximum combined size of all screenshots attached to one feedback record.</summary>
        public long MaxScreenshotTotalBytes { get; set; } = 12 * 1024 * 1024;

        /// <summary>When false, Debug-level records are dropped before hitting the disk.</summary>
        public bool CaptureDebugLevel { get; set; }

        /// <summary>Minimum level for framework log messages bridged through <c>ILogger</c>.</summary>
        public LogLevel MinimumFrameworkLevel { get; set; } = LogLevel.Warning;

        /// <summary>Bounded capacity of the in-memory log channel. Excess records are dropped.</summary>
        public int LogChannelCapacity { get; set; } = 2048;

        /// <summary>Default for the feedback dialog's "attach diagnostics" switch.</summary>
        public bool AttachDiagnosticsByDefault { get; set; } = true;

        public string LogsDirectory => Path.Combine(RootDirectory, "logs");

        public string FeedbackDirectory => Path.Combine(RootDirectory, "feedback");

        public string ExportsDirectory => Path.Combine(RootDirectory, "exports");
    }
}
