using System;
using System.Globalization;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public static class DateParsingHelper
    {
        public static bool TryParseAnyDate(string input, out DateTime value)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                value = default;
                return false;
            }

            string[] formats = new[]
            {
                "dd.MM.yyyy HH:mm:ss", "dd.MM.yyyy HH:mm", "dd.MM.yyyy",
                "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy",
                "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd",
                "MM/dd/yyyy HH:mm:ss", "MM/dd/yyyy HH:mm", "MM/dd/yyyy",
            };

            var styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal;

            if (DateTime.TryParseExact(input, formats, CultureInfo.InvariantCulture, styles, out value)) return true;
            if (DateTime.TryParse(input, new CultureInfo("ru-RU"), styles, out value)) return true;
            if (DateTime.TryParse(input, CultureInfo.InvariantCulture, styles, out value)) return true;
            return DateTime.TryParse(input, CultureInfo.CurrentCulture, styles, out value);
        }
    }
}
