using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public static class FnsQrParser
    {
        public class FnsQrData
        {
            public DateTime? Date { get; set; }
            public decimal? Sum { get; set; }
            public string? TransactionCode { get; set; }
            public string? Fn { get; set; }
            public string? Fd { get; set; }
            public string? Fp { get; set; }
            public string? N { get; set; }
        }

        public static FnsQrData Parse(string qrString)
        {
            var data = new FnsQrData();
            if (string.IsNullOrWhiteSpace(qrString)) return data;

            // Check for 24-char hex transaction code directly
            // Format check: 24 hex characters
            if (Regex.IsMatch(qrString, @"^[0-9A-Fa-f]{24}$"))
            {
                data.TransactionCode = qrString.ToUpperInvariant();
                return data;
            }

            // Example format: t=20200810T143600&s=173.00&fn=9282440300681577&i=39540&fp=2155057088&n=1
            
            // Parse Date: t=YYYYMMDDThhmmss or t=YYYYMMDDThhmm (no seconds)
            var dateMatch = Regex.Match(qrString, @"t=(\d{8}T\d{6}|\d{8}T\d{4})");
            if (dateMatch.Success)
            {
                var formats = dateMatch.Groups[1].Value.Length == 15
                    ? new[] { "yyyyMMddTHHmmss" }
                    : new[] { "yyyyMMddTHHmm", "yyyyMMddTHHmmss" };
                if (DateTime.TryParseExact(dateMatch.Groups[1].Value, formats,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
                {
                    data.Date = date;
                }
            }

            data.Fn = ExtractParam(qrString, "fn");
            data.Fd = ExtractParam(qrString, "i");
            data.Fp = ExtractParam(qrString, "fp");
            data.N = ExtractParam(qrString, "n");

            // Parse Sum: s=123.45
            var sumMatch = Regex.Match(qrString, @"s=([\d.,]+)");
            if (sumMatch.Success && MoneyParser.TryParse(sumMatch.Groups[1].Value, out var sum))
            {
                data.Sum = sum;
            }

            return data;
        }

        private static string? ExtractParam(string qrString, string name)
        {
            var m = Regex.Match(qrString, $@"(?:^|&){Regex.Escape(name)}=(\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
