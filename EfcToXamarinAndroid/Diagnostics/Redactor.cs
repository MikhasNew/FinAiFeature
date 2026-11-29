using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Removes credentials and personally identifiable information from diagnostics.
    /// Credentials are always removed; financial fields are removed only in
    /// <see cref="PrivacyMode.Strict"/>.
    /// </summary>
    public sealed class Redactor
    {
        public const string Placeholder = "[redacted]";

        private static readonly HashSet<string> AlwaysSensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "password", "passwd", "pwd", "secret", "clientsecret", "client_secret",
            "token", "accesstoken", "access_token", "refreshtoken", "refresh_token",
            "idtoken", "id_token", "authorization", "auth", "cookie", "setcookie",
            "set-cookie", "apikey", "api_key", "privatekey", "private_key",
            "email", "mail", "phone", "mobile", "phonenumber", "phone_number",
            "card", "cardnumber", "card_number", "pan", "iban", "bic",
            "passport", "ssn", "taxid", "tax_id"
        };

        private static readonly string[] SensitiveKeyFragments =
        {
            "password", "secret", "token", "authorization", "cookie",
            "apikey", "privatekey", "email", "phone", "mobile", "cardnumber",
            "iban", "passport"
        };

        private static readonly string[] FinancialKeyFragments =
        {
            "amount", "sum", "total", "balance", "mcc", "description",
            "shop", "merchant", "tag", "sender", "recipient", "counterparty", "price"
        };

        private static readonly Regex OAuthQueryRegex = new(
            @"([?&](?:code|access_token|refresh_token|id_token)=)[^&\s]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex KeyValueSecretRegex = new(
            @"\b(password|passwd|pwd|secret|client_secret|clientsecret|token|access_token|refresh_token|id_token|authorization|api_key|apikey)\b\s*[=:]\s*[^\s,;&""']+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex BearerRegex = new(
            @"\bBearer\s+[A-Za-z0-9._\-]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex EmailRegex = new(
            @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex CardRegex = new(
            @"\b\d{4}[ -]?\d{4}[ -]?\d{4}[ -]?\d{1,7}\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private const int MaxDepth = 4;
        private const int MaxCollectionItems = 50;

        public Redactor(PrivacyMode privacyMode = PrivacyMode.Diagnostic)
        {
            PrivacyMode = privacyMode;
        }

        public PrivacyMode PrivacyMode { get; set; }

        public LogRecord Apply(LogRecord record)
        {
            record.Message = RedactText(record.Message);
            record.Event = RedactText(record.Event);
            record.Screen = RedactText(record.Screen);

            if (record.Exception != null)
            {
                Apply(record.Exception);
            }

            if (record.Context != null)
            {
                record.Context = Normalize(record.Context, 0) as Dictionary<string, object?>;
            }

            if (record.Breadcrumbs != null)
            {
                foreach (var breadcrumb in record.Breadcrumbs)
                {
                    breadcrumb.Action = RedactText(breadcrumb.Action) ?? string.Empty;
                    if (breadcrumb.Data != null)
                    {
                        breadcrumb.Data = Normalize(breadcrumb.Data, 0) as Dictionary<string, object?>;
                    }
                }
            }

            return record;
        }

        public string? RedactText(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            var result = OAuthQueryRegex.Replace(text, "$1" + Placeholder);
            result = KeyValueSecretRegex.Replace(result, "$1=" + Placeholder);
            result = BearerRegex.Replace(result, "Bearer " + Placeholder);
            result = EmailRegex.Replace(result, Placeholder);
            result = CardRegex.Replace(result, Placeholder);
            return result;
        }

        private void Apply(ExceptionInfo info)
        {
            info.Message = RedactText(info.Message);
            if (info.Inner != null)
            {
                Apply(info.Inner);
            }
        }

        private object? Normalize(object? value, int depth)
        {
            if (value == null || depth > MaxDepth)
            {
                return null;
            }

            switch (value)
            {
                case string text:
                    return RedactText(text);
                case bool or byte or sbyte or short or ushort or int or uint or long or ulong:
                    return value;
                case float or double or decimal:
                    return value;
                case DateTime dateTime:
                    return dateTime;
                case DateTimeOffset dateTimeOffset:
                    return dateTimeOffset;
                case Guid guid:
                    return guid.ToString();
                case Enum:
                    return value.ToString();
                case IDictionary<string, object?> dictionary:
                    return NormalizeDictionary(dictionary, depth);
                case IDictionary otherDictionary:
                    return NormalizeDictionary(
                        otherDictionary.Keys.Cast<object>()
                            .ToDictionary(key => key.ToString() ?? string.Empty, key => otherDictionary[key]),
                        depth);
                case IEnumerable enumerable:
                    return enumerable.Cast<object?>()
                        .Take(MaxCollectionItems)
                        .Select(item => Normalize(item, depth + 1))
                        .ToList();
                default:
                    return RedactText(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }

        private Dictionary<string, object?> NormalizeDictionary(
            IDictionary<string, object?> source,
            int depth)
        {
            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in source.Take(MaxCollectionItems))
            {
                if (IsSensitiveKey(pair.Key))
                {
                    result[pair.Key] = Placeholder;
                    continue;
                }

                if (PrivacyMode == PrivacyMode.Strict && IsFinancialKey(pair.Key))
                {
                    result[pair.Key] = Placeholder;
                    continue;
                }

                result[pair.Key] = Normalize(pair.Value, depth + 1);
            }

            return result;
        }

        private static bool IsSensitiveKey(string key)
        {
            if (AlwaysSensitiveKeys.Contains(key))
            {
                return true;
            }

            var normalized = NormalizeKey(key);

            if (SensitiveKeyFragments.Any(normalized.Contains))
            {
                return true;
            }

            return normalized.Contains("code") &&
                   (normalized.Contains("auth") || normalized.Contains("oauth") ||
                    normalized.Contains("verification"));
        }

        private static bool IsFinancialKey(string key)
        {
            var normalized = NormalizeKey(key);
            return FinancialKeyFragments.Any(normalized.Contains);
        }

        private static string NormalizeKey(string key) =>
            key.Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();
    }
}
