using System;
using System.Collections.Generic;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Structured logging facade used by application and UI code.
    /// Implementations must never throw: diagnostics failures must not break the app.
    /// </summary>
    public interface IAppLogger
    {
        string SessionId { get; }

        string? CurrentScreen { get; }

        string? CurrentCorrelationId { get; }

        void SetScreen(string? screen);

        void LogDebug(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null);

        void LogInfo(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null);

        void LogWarning(string eventName, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? context = null);

        void LogError(string eventName, Exception exception, string? message = null,
            IReadOnlyDictionary<string, object?>? context = null);

        void LogError(string eventName, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? context = null);

        /// <summary>Records an unhandled exception and flushes it synchronously to a crash file.</summary>
        void LogFatal(string eventName, Exception? exception, string? message = null,
            IReadOnlyDictionary<string, object?>? context = null);

        /// <summary>Remembers a user or system action for the next error report.</summary>
        void Breadcrumb(string action, IReadOnlyDictionary<string, object?>? data = null);

        /// <summary>Groups log records produced during one operation under a shared id.</summary>
        IDisposable BeginCorrelation(string name);
    }
}
