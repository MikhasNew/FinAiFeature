using System;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Process-wide access point for crash handlers that run outside the DI container.
    /// </summary>
    public static class DiagnosticsRuntime
    {
        private static IAppLogger? _current;

        public static IAppLogger? Current => _current;

        public static void Initialize(IAppLogger logger) => _current = logger;

        public static void Reset() => _current = null;
    }
}
