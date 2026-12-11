using System;
using System.Text;

namespace EfcToXamarinAndroid.Core.Services
{
    /// <summary>
    /// Single sender-normalization used by the live listener, the bulk reader
    /// and the parser (W2-5): trim, ignore case, drop a leading '+' and
    /// grouping characters (spaces/dashes) so "+375 ..." matches "375...".
    /// </summary>
    public static class SmsSenderNormalizer
    {
        public static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            foreach (var ch in value.Trim())
            {
                if (ch == '+' && sb.Length == 0) continue;
                if (ch == ' ' || ch == '-' || ch == '\u00A0') continue;
                sb.Append(ch);
            }
            return sb.ToString();
        }

        public static bool Matches(string? configured, string? actual)
        {
            var a = Normalize(configured);
            var b = Normalize(actual);
            return a.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
