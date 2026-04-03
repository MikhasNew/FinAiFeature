using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public class SmsTransactionParser : IParserStrategy<List<Sms>>
    {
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
                    var msg = sms.getMsg();
                    var config = bankConfigurations.FirstOrDefault(x => x.SmsNumber == sms.getAddress());
                    var belarusbankSmsRegex = config?.SmsParseRegex;

                    if (belarusbankSmsRegex == null)
                    {
                        Console.WriteLine("SmsParseRegex is null for address: " + sms.getAddress());
                        continue;
                    }

                    var parselableOperTyp = new Regex(belarusbankSmsRegex.OperacionTyp).Match(msg).Value;

                    if (string.IsNullOrEmpty(parselableOperTyp))
                    {
                        // Some legacy logic used to throw here, but for a service it's better to log and continue
                        Console.WriteLine($"Parsed operation type is null or empty. SmsNumber={config.SmsNumber}");
                        continue;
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

                    string dateStr = new Regex(belarusbankSmsRegex.Date).Match(msg).Value;
                    if (!string.IsNullOrEmpty(dateStr))
                    {
                        if (DateParsingHelper.TryParseAnyDate(dateStr, out DateTime dateValue))
                        {
                            var dataItem = new DataItem(operType, dateValue);
                            
                            // Use existing ParseStringToFloat if needed, but the original code used float.TryParse with ci
                            dataItem.Sum = float.TryParse(new Regex(belarusbankSmsRegex.Sum).Match(msg).Value, NumberStyles.Any, ci, out float tempSum) ? tempSum : default;
                            dataItem.Balance = float.TryParse(new Regex(belarusbankSmsRegex.Balance).Match(msg).Value, NumberStyles.Any, ci, out float tempBalance) ? tempBalance : default;
                            dataItem.Karta = int.TryParse(new Regex(belarusbankSmsRegex.Karta).Match(msg).Value, NumberStyles.Any, ci, out int tempKarta) ? tempKarta : default;
                            dataItem.MCC = int.TryParse(new Regex(belarusbankSmsRegex.Mcc).Match(msg).Value, NumberStyles.Any, ci, out int tempMcc) ? tempMcc : default;
                            dataItem.Descripton = new Regex(belarusbankSmsRegex.Descripton).Match(msg).Value.Trim().ToUpper();
                            dataItem.SmsAdress = sms.getAddress();
                            
                            if (operType == OperacionTyps.UNREACHABLE)
                                dataItem.UnreachableOperacionTyp = parselableOperTyp;

                            data.Add(dataItem);
                        }
                    }
                }
            });

            return data;
        }
    }
}
