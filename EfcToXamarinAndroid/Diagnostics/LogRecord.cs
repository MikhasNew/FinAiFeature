using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// One line in <c>logs/app-*.jsonl</c>. Kept flat and self-contained so it can be
    /// sliced, grepped and fed to an LLM without additional context.
    /// </summary>
    public sealed class LogRecord
    {
        public int Schema { get; set; } = DiagnosticsOptions.CurrentSchemaVersion;

        public DateTimeOffset Ts { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Trace, Debug, Information, Warning, Error or Fatal.</summary>
        public string Level { get; set; } = "Information";

        /// <summary>Stable dotted event name, for example "SmsProcessing.Initialize".</summary>
        public string? Event { get; set; }

        public string? Message { get; set; }

        public string? SessionId { get; set; }

        public string? CorrelationId { get; set; }

        /// <summary>Parent correlation id for nested scopes; null at the root.</summary>
        public string? ParentCorrelationId { get; set; }

        /// <summary>Current route, for example "/settings".</summary>
        public string? Screen { get; set; }

        public string? Platform { get; set; }

        public string? AppVersion { get; set; }

        /// <summary>Stable hash of exception type + top stack frame; used for grouping.</summary>
        public string? Fingerprint { get; set; }

        public ExceptionInfo? Exception { get; set; }

        public List<Breadcrumb>? Breadcrumbs { get; set; }

        public Dictionary<string, object?>? Context { get; set; }
    }

    public sealed class ExceptionInfo
    {
        public string Type { get; set; } = "System.Exception";

        public string? Message { get; set; }

        /// <summary>Trimmed stack frames without source paths.</summary>
        public List<string>? Stack { get; set; }

        public ExceptionInfo? Inner { get; set; }

        private static readonly Regex FrameRegex = new(
            @"^\s*at\s+(?<frame>.+?)(?:\s+in\s+.+)?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static ExceptionInfo From(Exception exception, int maxFrames)
        {
            var info = new ExceptionInfo
            {
                Type = exception.GetType().FullName ?? exception.GetType().Name,
                Message = exception.Message
            };

            if (!string.IsNullOrWhiteSpace(exception.StackTrace))
            {
                info.Stack = exception.StackTrace
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line =>
                    {
                        var match = FrameRegex.Match(line);
                        return match.Success ? match.Groups["frame"].Value.Trim() : line.Trim();
                    })
                    .Where(line => line.Length > 0)
                    .Take(Math.Max(1, maxFrames))
                    .ToList();
            }

            if (exception.InnerException != null)
            {
                info.Inner = From(exception.InnerException, Math.Max(1, maxFrames / 2));
            }

            return info;
        }

        public static ExceptionInfo From(Exception exception) => From(exception, 40);
    }

    public sealed class Breadcrumb
    {
        public DateTimeOffset Ts { get; set; } = DateTimeOffset.UtcNow;

        public string Action { get; set; } = string.Empty;

        public string? Screen { get; set; }

        public Dictionary<string, object?>? Data { get; set; }
    }
}
