using System;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Persisted diagnostics preferences. Stored inside <c>ConfigBank.json</c> so they
    /// survive application restarts.
    /// </summary>
    public sealed class DiagnosticsSettings
    {
        public bool Enabled { get; set; } = true;

        /// <summary>"diagnostic" (default) or "strict".</summary>
        public string PrivacyMode { get; set; } = "diagnostic";

        public int MaxLogFiles { get; set; } = 7;

        public int RetentionDays { get; set; } = 14;

        public bool AttachDiagnosticsByDefault { get; set; } = true;

        public PrivacyMode ToPrivacyMode() =>
            string.Equals(PrivacyMode, "strict", StringComparison.OrdinalIgnoreCase)
                ? EfcToXamarinAndroid.Core.Diagnostics.PrivacyMode.Strict
                : EfcToXamarinAndroid.Core.Diagnostics.PrivacyMode.Diagnostic;
    }
}
