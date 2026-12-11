using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Services;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public class SmsTransactionParser : IParserStrategy<List<Sms>>
    {
        private static readonly Regex CurrencyAmountRegex = new(
            @"(?<!\d)(?<amount>(?:\d{1,3}(?:[ \u00A0\u202F.,]\d{3})+|\d+)(?:[.,]\d{1,2})?)\s*(?<cur>BYN\b|RUB\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AnyCurrencyRegex = new(
            @"(?<!\d)(?:\d{1,3}(?:[ \u00A0\u202F.,]\d{3})+|\d+)(?:[.,]\d{1,2})?\s*(?<cur>[A-Z]{3}\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public async Task<List<DataItem>> ParseAsync(List<Sms> smsList, List<BankConfiguration> bankConfigurations)
        {
            var data = new List<DataItem>();
            if (smsList == null || bankConfigurations == null) return data;

            await Task.Run(() =>
            {
                foreach (Sms sms in smsList)
                {
                    try
                    {
                        var msg = sms?.getMsg() ?? string.Empty;
                        var config = bankConfigurations.FirstOrDefault(x =>
                            SmsSenderNormalizer.Matches(x.SmsNumber, sms?.getAddress()));
                        var regexes = config?.SmsParseRegex;

                        if (regexes == null)
                        {
                            // Never drop silently: surface the skip (W2-3 §5.1).
                            DiagnosticsRuntime.Current?.LogWarning("Sms.Parse.NoConfig",
                                "SMS sender has no bank configuration; skipped", null,
                                new Dictionary<string, object?> { ["sender"] = sms?.getAddress() });
                            Console.WriteLine($"SMS parse skipped (no config): {sms?.getAddress()}");
                            continue;
                        }

                        var parselableOperTyp = string.IsNullOrWhiteSpace(regexes.OperacionTyp)
                            ? string.Empty
                            : new Regex(regexes.OperacionTyp).Match(msg).Value.Trim();

                        OperacionTyps operType;
                        if (config.PaymentTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.OPLATA;
                        else if (config.DepositTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.ZACHISLENIE;
                        else if (config.CashTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.NALICHNYE;
                        else
                            operType = OperacionTyps.UNREACHABLE;

                        // --- Date (W2-3): configured → sms.Time epoch → Now+quarantine note ---
                        var unreachableNotes = new List<string>();
                        DateTime dateValue;
                        var dateIsFallbackNow = false;
                        var dateStr = string.IsNullOrWhiteSpace(regexes.Date)
                            ? string.Empty
                            : ExtractGroup(new Regex(regexes.Date).Match(msg));
                        if (!string.IsNullOrEmpty(dateStr) && DateParsingHelper.TryParseAnyDate(dateStr, out dateValue))
                        {
                            // parsed from text
                        }
                        else if (TryParseSmsEpoch(sms, out dateValue))
                        {
                            unreachableNotes.Add("Дата взята из времени SMS (в тексте не найдена)");
                        }
                        else
                        {
                            dateValue = DateTime.Now;
                            dateIsFallbackNow = true;
                            unreachableNotes.Add("Не удалось определить дату SMS");
                        }

                        var dataItem = new DataItem(operType, dateValue);

                        // --- Sum (W2-4): configured pattern, no first-amount fallback when pattern misses ---
                        var currencyBad = false;
                        if (TryParseSum(msg, regexes.Sum, out var sum, out var sumCurrency))
                        {
                            if (sumCurrency != null && sumCurrency is not ("BYN" or "RUB"))
                            {
                                currencyBad = true;
                                unreachableNotes.Add($"Валюта {sumCurrency} не поддерживается");
                            }
                            dataItem.Sum = currencyBad ? 0m : Math.Abs(sum);
                        }
                        else
                        {
                            unreachableNotes.Add("Не удалось определить сумму операции");
                        }

                        dataItem.Balance = MoneyParser.TryParse(
                            ExtractGroup(MatchOrNull(regexes.Balance, msg)), out var bal) ? bal : 0m;
                        dataItem.Karta = int.TryParse(
                            ExtractDigits(ExtractGroup(MatchOrNull(regexes.Karta, msg))), out var karta) ? karta : 0;
                        dataItem.MCC = int.TryParse(
                            ExtractDigits(ExtractGroup(MatchOrNull(regexes.Mcc, msg))), out var mcc) ? mcc : 0;
                        dataItem.Descripton = string.IsNullOrWhiteSpace(regexes.Descripton)
                            ? msg.Trim().ToUpper()
                            : new Regex(regexes.Descripton).Match(msg).Value.Trim().ToUpper();
                        dataItem.SmsAdress = sms!.getAddress();

                        if (currencyBad || !TryParseSum(msg, regexes.Sum, out _, out _) || dateIsFallbackNow)
                        {
                            dataItem.OperacionTyp = OperacionTyps.UNREACHABLE;
                        }

                        if (dataItem.OperacionTyp == OperacionTyps.UNREACHABLE)
                        {
                            dataItem.UnreachableOperacionTyp =
                                string.IsNullOrEmpty(parselableOperTyp)
                                    ? "Не удалось определить тип операции"
                                    : parselableOperTyp;
                            if (unreachableNotes.Count > 0 || string.IsNullOrWhiteSpace(dataItem.UnreachableText))
                                dataItem.UnreachableText = string.Join("; ", unreachableNotes);
                        }

                        data.Add(dataItem);
                    }
                    catch (Exception ex)
                    {
                        // Never vanish silently: log and keep an UNREACHABLE trace when possible.
                        DiagnosticsRuntime.Current?.LogError("Sms.Parse.Failed", ex, "SMS parse failed",
                            new Dictionary<string, object?> { ["sender"] = sms?.getAddress() });
                        Console.WriteLine($"SMS parse skipped: {ex.Message}");
                    }
                }
            });

            return data;
        }

        private static Match? MatchOrNull(string? pattern, string msg)
            => string.IsNullOrWhiteSpace(pattern) ? null : new Regex(pattern).Match(msg);

        /// <summary>Last successful capture group (handles label-in-lookbehind patterns), else whole match.</summary>
        private static string ExtractGroup(Match? match)
        {
            if (match == null || !match.Success) return string.Empty;
            for (var i = match.Groups.Count - 1; i >= 1; i--)
            {
                if (match.Groups[i].Success && match.Groups[i].Length > 0)
                    return match.Groups[i].Value.Trim();
            }
            return match.Value.Trim();
        }

        private static string ExtractDigits(string value)
        {
            var digits = new string(value.Where(char.IsDigit).ToArray());
            return digits;
        }

        private static bool TryParseSmsEpoch(Sms? sms, out DateTime date)
        {
            date = default;
            var raw = sms?.getTime();
            if (string.IsNullOrWhiteSpace(raw)) return false;
            if (!long.TryParse(raw, out var ms) || ms <= 0) return false;
            try { date = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime; return true; }
            catch { return false; }
        }

        /// <returns>true when a sum was recognized; currency is the following 3-letter code if any.</returns>
        private static bool TryParseSum(string message, string? configuredPattern, out decimal sum, out string? currency)
        {
            sum = 0m;
            currency = null;

            if (!string.IsNullOrWhiteSpace(configuredPattern))
            {
                var configuredMatch = Regex.Match(message, configuredPattern);
                if (configuredMatch.Success)
                {
                    // Prefer a complete grouped amount (BYN/RUB) containing the configured match.
                    var completeAmountMatch = CurrencyAmountRegex.Matches(message)
                        .Cast<Match>()
                        .Where(match =>
                            match.Index <= configuredMatch.Index &&
                            match.Index + match.Length >= configuredMatch.Index + configuredMatch.Length)
                        .OrderByDescending(match => match.Length)
                        .FirstOrDefault();

                    if (completeAmountMatch != null &&
                        TryParseAmount(completeAmountMatch.Groups["amount"].Value, out sum))
                    {
                        currency = completeAmountMatch.Groups["cur"].Value.ToUpperInvariant();
                        return true;
                    }

                    var candidate = ExtractGroup(configuredMatch);
                    if (TryParseAmount(candidate, out sum) || TryParseAmount(configuredMatch.Value, out sum))
                    {
                        currency = FindCurrencyAfter(message, configuredMatch);
                        return true;
                    }
                }

                // Configured pattern missed: NO first-amount fallback (W2-4).
                return false;
            }

            var amountMatch = CurrencyAmountRegex.Match(message);
            if (amountMatch.Success && TryParseAmount(amountMatch.Groups["amount"].Value, out sum))
            {
                currency = amountMatch.Groups["cur"].Value.ToUpperInvariant();
                return true;
            }

            // Foreign-currency amount present but unsupported → quarantine signal via currency out.
            var anyMatch = AnyCurrencyRegex.Match(message);
            if (anyMatch.Success)
            {
                currency = anyMatch.Groups["cur"].Value.ToUpperInvariant();
                return false;
            }

            return false;
        }

        private static string? FindCurrencyAfter(string message, Match amountMatch)
        {
            var rest = message.Substring(amountMatch.Index + amountMatch.Length);
            var m = Regex.Match(rest, @"^\s*([A-Za-z]{3})\b");
            return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
        }

        private static bool TryParseAmount(string value, out decimal sum)
            => MoneyParser.TryParse(value, out sum);
    }
}
