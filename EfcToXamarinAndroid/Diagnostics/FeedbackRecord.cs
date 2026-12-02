using System;
using System.Collections.Generic;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// One line in <c>feedback/feedback.jsonl</c>. The record is self-contained:
    /// it carries the user text plus the context needed to reproduce the situation.
    /// </summary>
    public sealed class FeedbackRecord
    {
        public int Schema { get; set; } = DiagnosticsOptions.CurrentSchemaVersion;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>bug | idea | ux | other</summary>
        public string Type { get; set; } = "other";

        /// <summary>Optional 1..5 rating.</summary>
        public int? Rating { get; set; }

        public string Message { get; set; } = string.Empty;

        public string? Expected { get; set; }

        public string? Contact { get; set; }

        public string? Screen { get; set; }

        public string? Platform { get; set; }

        public string? AppVersion { get; set; }

        public string? SessionId { get; set; }

        public string? CorrelationId { get; set; }

        public bool DiagnosticsAttached { get; set; }

        public string PrivacyMode { get; set; } = "diagnostic";

        /// <summary>Relative path to the attachment folder, when diagnostics were attached.</summary>
        public string? AttachmentPath { get; set; }

        /// <summary>Screenshots stored next to the record, if the user attached any.</summary>
        public List<FeedbackScreenshot>? Screenshots { get; set; }

        public Dictionary<string, object?>? Context { get; set; }
    }

    /// <summary>
    /// What the UI collects before it is persisted by <see cref="DiagnosticsService"/>.
    /// </summary>
    public sealed class FeedbackDraft
    {
        public string Type { get; set; } = "other";

        public int? Rating { get; set; }

        public string Message { get; set; } = string.Empty;

        public string? Expected { get; set; }

        public string? Contact { get; set; }

        public bool AttachDiagnostics { get; set; } = true;

        /// <summary>Optional screenshots selected in the feedback dialog.</summary>
        public List<ScreenshotAttachment>? Screenshots { get; set; }

        public bool Consent { get; set; }

        public Dictionary<string, object?>? Context { get; set; }
    }

    /// <summary>
    /// Short description of what will be attached to a feedback record.
    /// Shown to the user before submission.
    /// </summary>
    public sealed class FeedbackAttachmentPreview
    {
        public string Screen { get; set; } = string.Empty;

        public string Platform { get; set; } = string.Empty;

        public string AppVersion { get; set; } = string.Empty;

        public string PrivacyMode { get; set; } = "diagnostic";

        public int RecentLogCount { get; set; }

        public int RecentErrorCount { get; set; }

        public int BreadcrumbCount { get; set; }

        public IReadOnlyList<string> Highlights { get; set; } = Array.Empty<string>();
    }
}
