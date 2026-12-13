using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Bridges Microsoft.Extensions.Logging (MAUI, Blazor, EF Core, HTTP) into the
    /// structured JSONL diagnostics store.
    /// </summary>
    public sealed class DiagnosticsLoggerProvider : ILoggerProvider
    {
        private readonly IAppLogger _logger;
        private readonly DiagnosticsOptions _options;

        public DiagnosticsLoggerProvider(IAppLogger logger, DiagnosticsOptions options)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public ILogger CreateLogger(string categoryName) =>
            new BridgeLogger(categoryName, _logger, _options);

        public void Dispose()
        {
            // Nothing to dispose: the diagnostics service owns its own lifetime.
        }

        private sealed class BridgeLogger : ILogger
        {
            private readonly string _category;
            private readonly IAppLogger _logger;
            private readonly DiagnosticsOptions _options;

            public BridgeLogger(string category, IAppLogger logger, DiagnosticsOptions options)
            {
                _category = category ?? "Framework";
                _logger = logger;
                _options = options;
            }

            private static readonly AsyncLocal<ScopeNode?> AmbientScope = new();

            private sealed class ScopeNode
            {
                public ScopeNode(string label, ScopeNode? parent)
                {
                    Label = label;
                    Parent = parent;
                }

                public string Label { get; }
                public ScopeNode? Parent { get; }
            }

            private sealed class ScopeHandle : IDisposable
            {
                private readonly ScopeNode? _previous;

                public ScopeHandle(ScopeNode? previous) => _previous = previous;

                public void Dispose() => AmbientScope.Value = _previous;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                var previous = AmbientScope.Value;
                AmbientScope.Value = new ScopeNode(FormatScopeState(state), previous);
                return new ScopeHandle(previous);
            }

            private static string FormatScopeState(object? state)
            {
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    var text = string.Join("; ", pairs
                        .Where(p => p.Key != "{OriginalFormat}")
                        .Select(p => $"{p.Key}={p.Value}"));
                    return text.Length > 200 ? text.Substring(0, 200) : text;
                }

                var label = state?.ToString() ?? string.Empty;
                return label.Length > 200 ? label.Substring(0, 200) : label;
            }

            private static Dictionary<string, object?>? BuildContext<TState>(EventId eventId, TState state)
            {
                Dictionary<string, object?>? context = null;

                void Put(string key, object? value)
                {
                    context ??= new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    context[key] = value;
                }

                if (eventId.Id != 0)
                {
                    Put("eventId", eventId.Id);
                }

                if (!string.IsNullOrEmpty(eventId.Name))
                {
                    Put("eventName", eventId.Name);
                }

                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    foreach (var pair in pairs)
                    {
                        if (pair.Key != "{OriginalFormat}")
                        {
                            Put(pair.Key, pair.Value);
                        }
                    }
                }

                var labels = new List<string>();
                for (var node = AmbientScope.Value; node != null; node = node.Parent)
                {
                    labels.Add(node.Label);
                }

                if (labels.Count > 0)
                {
                    labels.Reverse();
                    Put("scopes", string.Join(" > ", labels));
                }

                return context;
            }

            public bool IsEnabled(LogLevel logLevel) =>
                logLevel != LogLevel.None && logLevel >= _options.MinimumFrameworkLevel;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                string message;
                try
                {
                    message = formatter(state, exception);
                }
                catch
                {
                    message = eventId.Name ?? "Framework log message";
                }

                var eventName = $"Framework.{ShortCategory(_category)}";
                var context = BuildContext(eventId, state);

                switch (logLevel)
                {
                    case LogLevel.Critical:
                        _logger.LogFatal(eventName, exception, message, context);
                        break;
                    case LogLevel.Error:
                        if (exception != null)
                        {
                            _logger.LogError(eventName, exception, message, context);
                        }
                        else
                        {
                            _logger.LogError(eventName, message, null, context);
                        }
                        break;
                    case LogLevel.Warning:
                        _logger.LogWarning(eventName, message, exception, context);
                        break;
                    case LogLevel.Information:
                        _logger.LogInfo(eventName, message, context);
                        break;
                    default:
                        _logger.LogDebug(eventName, message, context);
                        break;
                }
            }

            private static string ShortCategory(string category)
            {
                if (string.IsNullOrEmpty(category))
                {
                    return "Unknown";
                }

                var lastDot = category.LastIndexOf('.');
                return lastDot >= 0 && lastDot < category.Length - 1
                    ? category.Substring(lastDot + 1)
                    : category;
            }
        }
    }
}
