using System;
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

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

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

                switch (logLevel)
                {
                    case LogLevel.Critical:
                        _logger.LogFatal(eventName, exception, message);
                        break;
                    case LogLevel.Error:
                        if (exception != null)
                        {
                            _logger.LogError(eventName, exception, message);
                        }
                        else
                        {
                            _logger.LogError(eventName, message);
                        }
                        break;
                    case LogLevel.Warning:
                        _logger.LogWarning(eventName, message, exception);
                        break;
                    case LogLevel.Information:
                        _logger.LogInfo(eventName, message);
                        break;
                    default:
                        _logger.LogDebug(eventName, message);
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
