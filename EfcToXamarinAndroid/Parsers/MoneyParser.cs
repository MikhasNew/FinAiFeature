using System;
using System.Globalization;
using System.Text;

namespace EfcToXamarinAndroid.Core.Parsers
{
    /// <summary>
    /// Culture-independent money parser shared by SMS/email/QR/PDF parsers (W2-2).
    /// Handles space/NBSP/narrow-NBSP grouping, comma or dot decimal separators,
    /// and dot/comma grouping (e.g. "1 500,50", "1.500,00", "150.50", "12 500.00").
    /// </summary>
    public static class MoneyParser
    {
        public static bool TryParse(string? input, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(input)) return false;

            var sb = new StringBuilder(input.Length);
            var negative = false;
            foreach (var ch in input.Trim())
            {
                if (ch == '-' && sb.Length == 0) { negative = true; continue; }
                if (char.IsWhiteSpace(ch) || ch == '\u00A0' || ch == '\u202F' || ch == '\u2009') continue;
                if (char.IsDigit(ch) || ch == '.' || ch == ',') sb.Append(ch);
                // Any other character (currency letters, symbols) is ignored.
            }

            var amount = sb.ToString().Trim('.', ',');
            if (string.IsNullOrEmpty(amount) || !ContainsDigit(amount)) return false;

            var lastDot = amount.LastIndexOf('.');
            var lastComma = amount.LastIndexOf(',');
            string normalized;

            if (lastDot >= 0 && lastComma >= 0)
            {
                // Later separator is the decimal one; earlier is grouping.
                var decimalSep = lastDot > lastComma ? '.' : ',';
                var groupingSep = decimalSep == '.' ? ',' : '.';
                normalized = amount.Replace(groupingSep.ToString(), string.Empty).Replace(decimalSep, '.');
            }
            else if (lastDot >= 0 || lastComma >= 0)
            {
                var sep = lastDot >= 0 ? '.' : ',';
                var first = amount.IndexOf(sep);
                var last = amount.LastIndexOf(sep);
                var trailing = amount.Length - last - 1;
                if (first != last)
                {
                    // Repeated separator: grouping (1.234.567) unless last group is 1-2 digits.
                    if (trailing is 1 or 2)
                    {
                        normalized = amount.Substring(0, last).Replace(sep.ToString(), string.Empty) + "." + amount.Substring(last + 1);
                    }
                    else
                    {
                        normalized = amount.Replace(sep.ToString(), string.Empty);
                    }
                }
                else if (trailing == 3 && last > 0)
                {
                    // Single separator followed by exactly 3 digits: grouping (1.500 / 1,500).
                    normalized = amount.Remove(last, 1);
                }
                else
                {
                    normalized = amount.Replace(sep, '.');
                }
            }
            else
            {
                normalized = amount;
            }

            if (!decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                return false;

            value = negative ? -parsed : parsed;
            return true;
        }

        public static decimal ParseOrZero(string? input) => TryParse(input, out var v) ? v : 0m;

        private static bool ContainsDigit(string s)
        {
            foreach (var c in s) if (char.IsDigit(c)) return true;
            return false;
        }
    }
}
