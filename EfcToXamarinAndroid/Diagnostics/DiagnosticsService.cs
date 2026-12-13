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
    /// Central diagnostics facade: structured logging, breadcrumbs, correlation,
    /// feedback collection, export and digest generation.
    /// </summary>
    public sealed class DiagnosticsService : IAppLogger, IAsyncDisposable
    {
        private static readonly AsyncLocal<CorrelationState?> AmbientCorrelation = new();

        private readonly DiagnosticsOptions _options;
        private readonly IAppStoragePaths _paths;
        private readonly Redactor _redactor;
        private readonly JsonlLogStore _logStore;
        private readonly FeedbackStore _feedbackStore;
        private readonly LinkedList<Breadcrumb> _breadcrumbs = new();
        private readonly object _breadcrumbLock = new();
        private readonly object _screenLock = new();
        private string? _screen;

        public DiagnosticsService(
            DiagnosticsOptions options,
            IAppStoragePaths paths,
            Redactor? redactor = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _redactor = redactor ?? new Redactor(options.PrivacyMode);
            _logStore = new JsonlLogStore(options, _redactor);
            _feedbackStore = new FeedbackStore(options);
            SessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        public string SessionId { get; }

        public string? CurrentScreen
        {
            get
            {
                lock (_screenLock)
                {
                    return _screen;
                }
            }
        }

        public string? CurrentCorrelationId => AmbientCorrelation.Value?.Id;

        public PrivacyMode PrivacyMode => _options.PrivacyMode;

        public DiagnosticsOptions Options => _options;

        public void SetScreen(string? screen)
        {
            lock (_screenLock)
            {
                _screen = string.IsNullOrWhiteSpace(screen)
                    ? null
                    : _redactor.RedactText(screen);
            }
        }

        public IDisposable BeginCorrelation(string name)
        {
            var previous = AmbientCorrelation.Value;
            var safeName = new string((name ?? "op")
                .Where(char.IsLetterOrDigit)
                .Take(16)
                .ToArray());
            if (safeName.Length == 0)
            {
                safeName = "op";
            }

            var id = $"{safeName}-{Guid.NewGuid():N}";
            AmbientCorrelation.Value = new CorrelationState
            {
                ParentId = previous?.Id,
                Id = id.Length > 48 ? id.Substring(0, 48) : id
            };

            return new CorrelationScope(previous);
        }

        public void LogDebug(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null)
        {
            if (!_options.CaptureDebugLevel)
            {
                return;
            }

            Write("Debug", eventName, message, null, context);
        }

        public void LogInfo(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null) =>
            Write("Information", eventName, message, null, context);

        public void LogWarning(
            string eventName,
            string message,
            Exception? exception = null,
            IReadOnlyDictionary<string, object?>? context = null) =>
            Write("Warning", eventName, message, exception, context);

        public void LogError(
            string eventName,
            Exception exception,
            string? message = null,
            IReadOnlyDictionary<string, object?>? context = null) =>
            Write("Error", eventName, message ?? exception?.Message, exception, context);

        public void LogError(
            string eventName,
            string message,
            Exception? exception = null,
            IReadOnlyDictionary<string, object?>? context = null) =>
            Write("Error", eventName, message, exception, context);

        public void LogFatal(
            string eventName,
            Exception? exception,
            string? message = null,
            IReadOnlyDictionary<string, object?>? context = null)
        {
            if (!_options.Enabled)
            {
                return;
            }

            try
            {
                var record = BuildRecord("Fatal", eventName, message ?? exception?.Message, exception, context);
                // Single write path: WriteCriticalAsync writes the crash file and
                // appends to the main log. Enqueueing as well would duplicate the record.
                var writeTask = _logStore.WriteCriticalAsync(record);
                if (writeTask.IsFaulted)
                {
                    _ = writeTask.Exception;
                }
                else if (!writeTask.IsCompleted)
                {
                    _ = writeTask.ContinueWith(
                        task => { _ = task.Exception; },
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default);
                }
            }
            catch
            {
                // Diagnostics must never break the caller.
            }
        }

        public void Breadcrumb(string action, IReadOnlyDictionary<string, object?>? data = null)
        {
            if (!_options.Enabled || string.IsNullOrWhiteSpace(action))
            {
                return;
            }

            var breadcrumb = new Breadcrumb
            {
                Ts = DateTimeOffset.UtcNow,
                Action = action,
                Screen = CurrentScreen,
                Data = data == null
                    ? null
                    : new Dictionary<string, object?>(data, StringComparer.OrdinalIgnoreCase)
            };

            lock (_breadcrumbLock)
            {
                _breadcrumbs.AddLast(breadcrumb);
                while (_breadcrumbs.Count > Math.Max(1, _options.MaxBreadcrumbs))
                {
                    _breadcrumbs.RemoveFirst();
                }
            }
        }

        public void UpdateSettings(DiagnosticsSettings settings)
        {
            if (settings == null)
            {
                return;
            }

            _options.Enabled = settings.Enabled;
            _options.AttachDiagnosticsByDefault = settings.AttachDiagnosticsByDefault;
            _options.PrivacyMode = settings.ToPrivacyMode();
            _options.MaxLogFiles = Math.Max(1, settings.MaxLogFiles);
            _options.RetentionDays = Math.Max(1, settings.RetentionDays);
            _redactor.PrivacyMode = _options.PrivacyMode;
        }

        public async Task<FeedbackAttachmentPreview> BuildAttachmentPreviewAsync(
            CancellationToken cancellationToken = default)
        {
            var recent = await _logStore.ReadRecentAsync(200, cancellationToken).ConfigureAwait(false);
            var crashes = await _logStore.ReadCrashesAsync(20, cancellationToken).ConfigureAwait(false);
            var errors = recent
                .Concat(crashes)
                .Where(IsError)
                .OrderByDescending(record => record.Ts)
                .Take(50)
                .ToList();

            var highlights = errors
                .Take(3)
                .Select(record => $"{record.Ts.ToLocalTime():dd.MM HH:mm} {record.Event}: {record.Message}")
                .ToList();

            return new FeedbackAttachmentPreview
            {
                Screen = CurrentScreen ?? "/",
                Platform = _paths.Platform,
                AppVersion = _paths.AppVersion,
                PrivacyMode = _options.PrivacyMode.ToString().ToLowerInvariant(),
                RecentLogCount = recent.Count,
                RecentErrorCount = errors.Count,
                BreadcrumbCount = SnapshotBreadcrumbs()?.Count ?? 0,
                Highlights = highlights
            };
        }

        public async Task<FeedbackRecord> SubmitFeedbackAsync(
            FeedbackDraft draft,
            CancellationToken cancellationToken = default)
        {
            if (draft == null)
            {
                throw new ArgumentNullException(nameof(draft));
            }

            if (string.IsNullOrWhiteSpace(draft.Message))
            {
                throw new ArgumentException("Feedback text is required.", nameof(draft));
            }

            if (!draft.Consent)
            {
                throw new InvalidOperationException("User consent is required before saving feedback.");
            }

            var screenshots = PrepareScreenshots(draft);
            var attachDiagnostics = draft.AttachDiagnostics && _options.Enabled;

            var record = new FeedbackRecord
            {
                Type = NormalizeType(draft.Type),
                Rating = draft.Rating is >= 1 and <= 5 ? draft.Rating : null,
                Message = _redactor.RedactText(Truncate(draft.Message.Trim(), 8000)) ?? string.Empty,
                Expected = _redactor.RedactText(Truncate(draft.Expected?.Trim(), 4000)),
                Contact = _redactor.RedactText(Truncate(draft.Contact?.Trim(), 200)),
                Screen = CurrentScreen,
                Platform = _paths.Platform,
                AppVersion = _paths.AppVersion,
                SessionId = SessionId,
                CorrelationId = CurrentCorrelationId,
                DiagnosticsAttached = attachDiagnostics,
                PrivacyMode = _options.PrivacyMode.ToString().ToLowerInvariant(),
                Context = _redactor.RedactDictionary(draft.Context)
            };

            if (attachDiagnostics || screenshots.Count > 0)
            {
                try
                {
                    if (attachDiagnostics)
                    {
                        var recent = await _logStore.ReadRecentAsync(200, cancellationToken).ConfigureAwait(false);
                        var crashes = await _logStore.ReadCrashesAsync(20, cancellationToken).ConfigureAwait(false);
                        var errors = recent
                            .Concat(crashes)
                            .Where(IsError)
                            .OrderByDescending(item => item.Ts)
                            .Take(50)
                            .ToList();

                        var attachment = new
                        {
                            schema = DiagnosticsOptions.CurrentSchemaVersion,
                            createdAt = record.CreatedAt,
                            preview = await BuildAttachmentPreviewAsync(cancellationToken).ConfigureAwait(false),
                            breadcrumbs = SnapshotBreadcrumbs(),
                            recentErrors = errors,
                            recentLogs = recent
                        };

                        var contextJson = JsonSerializer.Serialize(attachment, DiagnosticsJson.Indented);
                        var snapshot = string.Join(
                            "\n",
                            recent.Select(item => JsonSerializer.Serialize(item, DiagnosticsJson.Compact)));

                        record.AttachmentPath = await _feedbackStore
                            .SaveAttachmentAsync(record, contextJson, snapshot, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        // Screenshot-only: minimal context, no preview/breadcrumbs/logs/errors.
                        var minimal = new
                        {
                            schema = DiagnosticsOptions.CurrentSchemaVersion,
                            createdAt = record.CreatedAt,
                            screen = record.Screen,
                            platform = record.Platform,
                            appVersion = record.AppVersion,
                            sessionId = record.SessionId,
                            privacyMode = record.PrivacyMode,
                            diagnosticsAttached = false,
                            screenshotCount = screenshots.Count
                        };

                        var minimalJson = JsonSerializer.Serialize(minimal, DiagnosticsJson.Indented);
                        record.AttachmentPath = await _feedbackStore
                            .SaveAttachmentAsync(record, minimalJson, null, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    if (screenshots.Count > 0)
                    {
                        record.Screenshots = (await _feedbackStore
                            .SaveScreenshotsAsync(record, screenshots, cancellationToken)
                            .ConfigureAwait(false))
                            .ToList();
                    }
                }
                catch
                {
                    _feedbackStore.DeleteAttachmentFolder(record);
                    throw;
                }
            }

            try
            {
                await _feedbackStore.AppendAsync(record, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                _feedbackStore.DeleteAttachmentFolder(record);
                throw;
            }

            LogInfo(
                "Feedback.Submitted",
                $"Feedback '{record.Type}' saved",
                new Dictionary<string, object?>
                {
                    ["feedbackId"] = record.Id,
                    ["diagnosticsAttached"] = record.DiagnosticsAttached,
                    ["screenshotCount"] = record.Screenshots?.Count ?? 0
                });

            return record;
        }

        public async Task<IReadOnlyList<FeedbackRecord>> GetFeedbackAsync(
            int maxRecords = 200,
            CancellationToken cancellationToken = default)
        {
            var records = await _feedbackStore.ReadAllAsync(cancellationToken).ConfigureAwait(false);
            return records
                .OrderByDescending(record => record.CreatedAt)
                .Take(Math.Max(1, maxRecords))
                .ToList();
        }

        public async Task<IReadOnlyList<LogRecord>> GetRecentErrorsAsync(
            int maxRecords = 100,
            CancellationToken cancellationToken = default)
        {
            var recent = await _logStore.ReadRecentAsync(2000, cancellationToken).ConfigureAwait(false);
            var crashes = await _logStore.ReadCrashesAsync(50, cancellationToken).ConfigureAwait(false);

            return recent
                .Concat(crashes)
                .Where(IsError)
                .OrderByDescending(record => record.Ts)
                .Take(Math.Max(1, maxRecords))
                .ToList();
        }

        public async Task<IReadOnlyList<LogRecord>> GetRecentLogsAsync(
            int maxRecords = 300,
            CancellationToken cancellationToken = default)
        {
            var recent = await _logStore.ReadRecentAsync(maxRecords, cancellationToken).ConfigureAwait(false);
            return recent;
        }

        public async Task<string?> GetFeedbackAttachmentAsync(
            FeedbackRecord record,
            CancellationToken cancellationToken = default)
        {
            return await _feedbackStore
                .ReadAttachmentAsync(record, "context.json", cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<string> ExportFeedbackAsync(
            string feedbackId,
            bool includeScreenshots = false,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(feedbackId))
            {
                throw new ArgumentException("Feedback ID is required.", nameof(feedbackId));
            }

            var records = await _feedbackStore.ReadAllAsync(cancellationToken).ConfigureAwait(false);
            var record = records.FirstOrDefault(item =>
                string.Equals(item.Id, feedbackId, StringComparison.Ordinal));
            if (record == null)
            {
                throw new KeyNotFoundException("The selected feedback record was not found.");
            }

            // Defense in depth: never export a diagnostic snapshot for a record
            // that was saved without diagnostics, even if files linger on disk.
            var contextJson = record.DiagnosticsAttached
                ? await _feedbackStore
                    .ReadAttachmentAsync(record, "context.json", cancellationToken)
                    .ConfigureAwait(false)
                : null;
            var logSnapshot = record.DiagnosticsAttached
                ? await _feedbackStore
                    .ReadAttachmentAsync(record, "logs.jsonl", cancellationToken)
                    .ConfigureAwait(false)
                : null;

            if (record.DiagnosticsAttached &&
                !string.IsNullOrWhiteSpace(record.AttachmentPath) &&
                contextJson == null)
            {
                throw new IOException("The selected feedback's diagnostic snapshot is unavailable.");
            }

            var screenshots = new List<ScreenshotAttachment>();
            if (includeScreenshots && record.Screenshots is { Count: > 0 })
            {
                foreach (var metadata in record.Screenshots)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var content = await _feedbackStore
                        .ReadScreenshotAsync(record, metadata, cancellationToken)
                        .ConfigureAwait(false);
                    if (content == null)
                    {
                        throw new IOException("A selected feedback screenshot is unavailable.");
                    }

                    screenshots.Add(new ScreenshotAttachment
                    {
                        FileName = metadata.FileName,
                        ContentType = metadata.ContentType,
                        Content = content
                    });
                }
            }

            return await DiagnosticsExporter.ExportFeedbackAsync(
                _options,
                record,
                contextJson,
                logSnapshot,
                screenshots,
                _redactor,
                cancellationToken).ConfigureAwait(false);
        }

        public Task<byte[]?> GetFeedbackScreenshotAsync(
            FeedbackRecord record,
            FeedbackScreenshot screenshot,
            CancellationToken cancellationToken = default)
        {
            return _feedbackStore.ReadScreenshotAsync(record, screenshot, cancellationToken);
        }

        /// <summary>Picker options that respect the current screenshot limits.</summary>
        public ScreenshotPickOptions CreateScreenshotPickOptions(int maxCount) =>
            new()
            {
                MaxCount = Math.Min(
                    Math.Max(1, maxCount),
                    Math.Max(1, _options.MaxFeedbackScreenshots)),
                MaxFileBytes = Math.Max(1, _options.MaxScreenshotBytes),
                Title = "Выберите скриншоты"
            };

        public async Task<string> ExportZipAsync(CancellationToken cancellationToken = default)
        {
            await FlushAsync().ConfigureAwait(false);
            return await DiagnosticsExporter.ExportAsync(_options, _paths, cancellationToken).ConfigureAwait(false);
        }

        public Task<string> BuildDigestAsync(int maxChars = 60000, CancellationToken cancellationToken = default) =>
            DiagnosticsDigestBuilder.BuildAsync(_options.RootDirectory, maxChars, cancellationToken);

        /// <summary>
        /// Human-readable exception summary for the clipboard, with the same
        /// redaction rules as the log store.
        /// </summary>
        public string BuildExceptionText(Exception? exception)
        {
            var builder = new StringBuilder();
            builder.AppendLine($"Time: {DateTimeOffset.UtcNow:O}");
            builder.AppendLine($"Screen: {CurrentScreen ?? "/"}");
            builder.AppendLine($"Session: {SessionId}");

            if (!string.IsNullOrEmpty(CurrentCorrelationId))
            {
                builder.AppendLine($"Correlation: {CurrentCorrelationId}");
            }

            builder.AppendLine($"Platform: {_paths.Platform} {_paths.AppVersion}");
            builder.AppendLine($"Privacy: {_options.PrivacyMode}");

            if (exception != null)
            {
                builder.AppendLine();
                builder.AppendLine(exception.ToString());
            }

            return _redactor.RedactText(builder.ToString()) ?? string.Empty;
        }

        public async Task ClearAsync(CancellationToken cancellationToken = default)
        {
            await _logStore.ClearAsync().ConfigureAwait(false);
            await _feedbackStore.ClearAsync().ConfigureAwait(false);

            lock (_breadcrumbLock)
            {
                _breadcrumbs.Clear();
            }

            LogInfo("Diagnostics.Cleared", "Local diagnostics were cleared by the user");
        }

        public async Task FlushAsync()
        {
            await _logStore.FlushAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            await _logStore.DisposeAsync().ConfigureAwait(false);
        }

        private void Write(
            string level,
            string eventName,
            string? message,
            Exception? exception,
            IReadOnlyDictionary<string, object?>? context)
        {
            if (!_options.Enabled)
            {
                return;
            }

            try
            {
                var record = BuildRecord(level, eventName, message, exception, context);
                _logStore.Enqueue(record);
            }
            catch
            {
                // Diagnostics must never break the caller.
            }
        }

        private LogRecord BuildRecord(
            string level,
            string eventName,
            string? message,
            Exception? exception,
            IReadOnlyDictionary<string, object?>? context)
        {
            var record = new LogRecord
            {
                Ts = DateTimeOffset.UtcNow,
                Level = level,
                Event = Truncate(eventName, 200),
                Message = Truncate(message, _options.MaxMessageLength),
                SessionId = SessionId,
                CorrelationId = CurrentCorrelationId,
                ParentCorrelationId = AmbientCorrelation.Value?.ParentId,
                Screen = CurrentScreen,
                Platform = _paths.Platform,
                AppVersion = _paths.AppVersion,
                Fingerprint = exception == null ? null : ErrorFingerprint.Compute(exception),
                Exception = exception == null
                    ? null
                    : ExceptionInfo.From(exception, _options.MaxStackFrames),
                Breadcrumbs = SnapshotBreadcrumbs(),
                Context = context == null
                    ? null
                    : new Dictionary<string, object?>(context, StringComparer.OrdinalIgnoreCase)
            };

            if (record.Exception != null)
            {
                Trim(record.Exception);
            }

            return _redactor.Apply(record);
        }

        private void Trim(ExceptionInfo info, int depth = 0)
        {
            info.Message = Truncate(info.Message, _options.MaxMessageLength);
            if (info.Inner != null && depth < 3)
            {
                Trim(info.Inner, depth + 1);
            }
        }

        private List<Breadcrumb>? SnapshotBreadcrumbs()
        {
            lock (_breadcrumbLock)
            {
                if (_breadcrumbs.Count == 0)
                {
                    return null;
                }

                return _breadcrumbs
                    .Select(item => new Breadcrumb
                    {
                        Ts = item.Ts,
                        Action = _redactor.RedactText(item.Action) ?? string.Empty,
                        Screen = _redactor.RedactText(item.Screen),
                        Data = item.Data == null
                            ? null
                            : _redactor.RedactDictionary(item.Data)
                    })
                    .ToList();
            }
        }

        private List<ScreenshotAttachment> PrepareScreenshots(FeedbackDraft draft)
        {
            var source = draft.Screenshots;
            if (source == null || source.Count == 0)
            {
                return new List<ScreenshotAttachment>();
            }

            var maxCount = Math.Max(1, _options.MaxFeedbackScreenshots);
            if (source.Count > maxCount)
            {
                throw new ArgumentException($"Можно приложить не больше {maxCount} скриншотов.");
            }

            var maxBytes = Math.Max(1, _options.MaxScreenshotBytes);
            var maxTotalBytes = Math.Max(maxBytes, _options.MaxScreenshotTotalBytes);
            var totalBytes = 0L;
            var result = new List<ScreenshotAttachment>(source.Count);

            foreach (var screenshot in source)
            {
                if (screenshot?.Content is not { Length: > 0 })
                {
                    throw new ArgumentException("Один из скриншотов пуст.");
                }

                var contentType = ScreenshotRules.ResolveContentType(
                    screenshot.ContentType,
                    screenshot.FileName);
                if (contentType == null)
                {
                    throw new ArgumentException(
                        "Поддерживаются только скриншоты PNG, JPEG, WEBP и GIF.");
                }

                if (!ScreenshotRules.HasValidImageSignature(screenshot.Content, contentType))
                {
                    throw new ArgumentException(
                        "Выбранный файл не является корректным изображением.");
                }

                if (screenshot.Content.LongLength > maxBytes)
                {
                    throw new ArgumentException(
                        $"Один скриншот не должен быть больше {FormatBytes(maxBytes)}.");
                }

                totalBytes += screenshot.Content.LongLength;
                if (totalBytes > maxTotalBytes)
                {
                    throw new ArgumentException(
                        $"Суммарный размер скриншотов не должен превышать {FormatBytes(maxTotalBytes)}.");
                }

                result.Add(new ScreenshotAttachment
                {
                    FileName = screenshot.FileName,
                    ContentType = contentType,
                    Content = screenshot.Content
                });
            }

            return result;
        }

        private static string FormatBytes(long bytes)
        {
            const long kilobyte = 1024;
            const long megabyte = kilobyte * 1024;

            return bytes >= megabyte
                ? $"{bytes / (double)megabyte:0.#} МБ"
                : $"{Math.Max(1, bytes / kilobyte)} КБ";
        }

        private static bool IsError(LogRecord record) =>
            string.Equals(record.Level, "Error", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(record.Level, "Fatal", StringComparison.OrdinalIgnoreCase);

        private static string NormalizeType(string? type) =>
            (type ?? "other").Trim().ToLowerInvariant() switch
            {
                "bug" => "bug",
                "idea" => "idea",
                "ux" => "ux",
                _ => "other"
            };

        private static string? Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || maxLength <= 0 || value.Length <= maxLength)
            {
                return value;
            }

            return value.Substring(0, maxLength) + "...";
        }

        private sealed class CorrelationState
        {
            public string? ParentId { get; init; }

            public string Id { get; init; } = string.Empty;
        }

        private sealed class CorrelationScope : IDisposable
        {
            private readonly CorrelationState? _previous;
            private bool _disposed;

            public CorrelationScope(CorrelationState? previous)
            {
                _previous = previous;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                AmbientCorrelation.Value = _previous;
            }
        }
    }
}
