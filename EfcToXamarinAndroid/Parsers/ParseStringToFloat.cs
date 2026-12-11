using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Parsers
{
    /// <summary>Legacy shim. Prefer MoneyParser (wave 2 cluster A2).</summary>
    public static class ParseStringToFloat
    {
        public static decimal GetDecimal(string numberString)
        {
            if (string.IsNullOrWhiteSpace(numberString)) return 0m;
            var cultureInfo = CultureInfo.InvariantCulture;
            if (Regex.IsMatch(numberString, @"^(:?[\d,]+\.)*\d+$"))
                cultureInfo = new CultureInfo("en-US");
            else if (Regex.IsMatch(numberString, @"^(:?[\d.]+,)*\d+$"))
                cultureInfo = new CultureInfo("ru-RU");
            return decimal.TryParse(numberString, NumberStyles.Float, cultureInfo, out var n) ? n : 0m;
        }

        [Obsolete("Use GetDecimal")]
        public static float GetFloat(string numberString) => (float)GetDecimal(numberString);
    }
}
