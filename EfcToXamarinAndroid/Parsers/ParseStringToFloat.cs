using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Parsers
{
    /// <summary>Legacy shim. Prefer MoneyParser (wave 2 cluster A2).</summary>
    public static class ParseStringToFloat
    {
        public static decimal GetDecimal(string numberString) => MoneyParser.ParseOrZero(numberString);

        [Obsolete("Use GetDecimal")]
        public static float GetFloat(string numberString) => (float)GetDecimal(numberString);
    }
}
