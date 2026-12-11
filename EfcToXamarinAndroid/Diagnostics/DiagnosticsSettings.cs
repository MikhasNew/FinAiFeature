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
            // Fail safe: only an explicit "diagnostic" opts into the looser mode.
            // Unknown/empty values fall back to Strict instead of leaking financial fields.
            string.Equals(PrivacyMode, "diagnostic", StringComparison.OrdinalIgnoreCase)
                ? EfcToXamarinAndroid.Core.Diagnostics.PrivacyMode.Diagnostic
                : EfcToXamarinAndroid.Core.Diagnostics.PrivacyMode.Strict;
    }
}
