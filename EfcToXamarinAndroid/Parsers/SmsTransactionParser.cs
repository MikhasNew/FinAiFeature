using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public class SmsTransactionParser : IParserStrategy<List<Sms>>
    {
        private static readonly Regex CurrencyAmountRegex = new(
            @"(?<!\d)(?<amount>(?:\d{1,3}(?:[ \u00A0\u202F.,]\d{3})+|\d+)(?:[.,]\d{1,2})?)\s*(?=BYN\b|RUB\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public async Task<List<DataItem>> ParseAsync(List<Sms> smsList, List<BankConfiguration> bankConfigurations)
        {
            var data = new List<DataItem>();
            if (smsList == null || bankConfigurations == null) return data;

            await Task.Run(() =>
            {
                var ci = (CultureInfo)CultureInfo.CurrentCulture.Clone();
                ci.NumberFormat.NumberDecimalSeparator = ".";

                foreach (Sms sms in smsList)
                {
                    try
                    {
                        var msg = sms?.getMsg();
                        var config = bankConfigurations.FirstOrDefault(x =>
                            string.Equals(x.SmsNumber, sms?.getAddress(), StringComparison.OrdinalIgnoreCase));
                        var belarusbankSmsRegex = config?.SmsParseRegex;

                        if (belarusbankSmsRegex == null)
                        {
                            continue;
                        }

                        var parselableOperTyp = string.Empty;
                        if (!string.IsNullOrWhiteSpace(belarusbankSmsRegex.OperacionTyp))
                        {
                            parselableOperTyp = new Regex(belarusbankSmsRegex.OperacionTyp).Match(msg ?? string.Empty).Value.Trim();
                        }

                        OperacionTyps operType;
                        if (config.PaymentTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.OPLATA;
                        else if (config.DepositTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.ZACHISLENIE;
                        else if (config.CashTemplates?.Contains(parselableOperTyp) == true)
                            operType = OperacionTyps.NALICHNYE;
                        else
                            operType = OperacionTyps.UNREACHABLE;

                        string dateStr = !string.IsNullOrWhiteSpace(belarusbankSmsRegex.Date)
                            ? new Regex(belarusbankSmsRegex.Date).Match(msg ?? string.Empty).Value
                            : string.Empty;
                        if (!string.IsNullOrEmpty(dateStr) &&
                            DateParsingHelper.TryParseAnyDate(dateStr, out DateTime dateValue))
                        {
                            var dataItem = new DataItem(operType, dateValue);
                            
                            dataItem.Sum = TryParseSum(msg ?? string.Empty, belarusbankSmsRegex.Sum, out var tempSum)
                                ? tempSum
                                : default;
                            dataItem.Balance = decimal.TryParse(new Regex(belarusbankSmsRegex.Balance).Match(msg).Value, NumberStyles.Any, ci, out decimal tempBalance) ? tempBalance : default;
                            dataItem.Karta = int.TryParse(new Regex(belarusbankSmsRegex.Karta).Match(msg).Value, NumberStyles.Any, ci, out int tempKarta) ? tempKarta : default;
                            dataItem.MCC = int.TryParse(new Regex(belarusbankSmsRegex.Mcc).Match(msg).Value, NumberStyles.Any, ci, out int tempMcc) ? tempMcc : default;
                            dataItem.Descripton = new Regex(belarusbankSmsRegex.Descripton).Match(msg).Value.Trim().ToUpper();
                            dataItem.SmsAdress = sms.getAddress();
                            
                            if (operType == OperacionTyps.UNREACHABLE)
                                dataItem.UnreachableOperacionTyp =
                                    string.IsNullOrEmpty(parselableOperTyp)
                                        ? "Не удалось определить тип операции"
                                        : parselableOperTyp;

                            data.Add(dataItem);
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"SMS parse skipped: {ex.Message}");
                    }
                }
            });

            return data;
        }

        private static bool TryParseSum(string message, string? configuredPattern, out decimal sum)
        {
            if (!string.IsNullOrWhiteSpace(configuredPattern))
            {
                var configuredMatch = Regex.Match(message, configuredPattern);
                if (configuredMatch.Success)
                {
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
                        return true;
                    }

                    if (TryParseAmount(configuredMatch.Value, out sum))
                        return true;
                }
            }

            var amountMatch = CurrencyAmountRegex.Match(message);
            if (amountMatch.Success && TryParseAmount(amountMatch.Groups["amount"].Value, out sum))
            {
                return true;
            }

            sum = default;
            return false;
        }

        private static bool TryParseAmount(string value, out decimal sum)
        {
            var normalized = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                if (!char.IsWhiteSpace(character) && character != '\u00A0' && character != '\u202F')
                {
                    normalized.Append(character);
                }
            }

            var amount = normalized.ToString();
            var lastDot = amount.LastIndexOf('.');
            var lastComma = amount.LastIndexOf(',');
            var decimalSeparator = Math.Max(lastDot, lastComma);

            if (lastDot >= 0 && lastComma >= 0)
            {
                var groupingSeparator = lastDot > lastComma ? ',' : '.';
                amount = amount.Replace(groupingSeparator.ToString(), string.Empty);
                decimalSeparator = amount.LastIndexOf(lastDot > lastComma ? '.' : ',');
            }
            else if (decimalSeparator >= 0 && amount.Length - decimalSeparator - 1 == 3)
            {
                amount = amount.Replace(amount[decimalSeparator].ToString(), string.Empty);
                decimalSeparator = -1;
            }

            if (decimalSeparator >= 0)
            {
                amount = amount.Remove(decimalSeparator, 1).Insert(decimalSeparator, ".");
            }

            return decimal.TryParse(amount, NumberStyles.Float, CultureInfo.InvariantCulture, out sum);
        }
    }
}
