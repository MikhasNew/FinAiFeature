using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using Tabula;
using Tabula.Extractors;
using UglyToad.PdfPig;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public class PdfBankReportParser : IParserStrategy<string>
    {
        public async Task<List<DataItem>> ParseAsync(string filePath, List<BankConfiguration> bankConfigurations)
        {
            var data = new List<DataItem>();
            if (string.IsNullOrWhiteSpace(filePath) || bankConfigurations == null || bankConfigurations.Count == 0) return data;

            var firstColmnName = bankConfigurations[0].PdfReportTemplate.FirstColumnName;
            var collCount = bankConfigurations[0].PdfReportTemplate.CollamnCount;
            var results = new List<string[]>();

            await Task.Run(() =>
            {
                using (var document = PdfDocument.Open(filePath, new ParsingOptions() { ClipPaths = true }))
                {
                    for (int i = 1; i <= document.NumberOfPages; i++)
                    {
                        var page = ObjectExtractor.Extract(document, i);
                        IExtractionAlgorithm ea = new SpreadsheetExtractionAlgorithm();
                        IReadOnlyList<Table> tables = ea.Extract(page);
                        
                        var filteredTables = tables.Where(x => x.ColumnCount == collCount)
                            .Where(x => x.Rows[0][0].ToString() == firstColmnName).ToList();

                        foreach (var tb in filteredTables)
                        {
                            for (int k = 1; k < tb.Cells.Count / collCount; k++)
                            {
                                var pr = tb.Cells.Skip(collCount * k).Take(collCount).Select(x => x.GetText()).ToArray();
                                results.Add(pr);
                            }
                        }
                    }
                }
            });

            PdfToDataItems(results, bankConfigurations[0], data);
            return data;
        }

        private void PdfToDataItems(List<string[]> rawRows, BankConfiguration config, List<DataItem> data)
        {
            var bc = config.PdfReportTemplate;
            var ci = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            ci.NumberFormat.NumberDecimalSeparator = ".";

            foreach (var str in rawRows)
            {
                OperacionTyps operType;
                if (str[bc.NomrColumnOfOperacionTyp] == bc.PaymentsName)
                {
                    if (bc.CashMCCs.Split(' ').Contains(str[bc.NomrColumnOfMCC]))
                        operType = OperacionTyps.NALICHNYE;
                    else
                        operType = OperacionTyps.OPLATA;
                }
                else
                {
                    operType = OperacionTyps.ZACHISLENIE;
                }

                if (DateParsingHelper.TryParseAnyDate(str[bc.NomrColumnOfDate], out DateTime dateValue))
                {
                    var dataItem = new DataItem(operType, dateValue);
                    dataItem.Sum = decimal.TryParse(str[bc.NomrColumnOfSum], NumberStyles.Any, ci, out decimal tempSum) ? tempSum : default;
                    dataItem.Balance = decimal.TryParse(str[bc.NomrColumnOfBalance], NumberStyles.Any, ci, out decimal tempBalance) ? tempBalance : default;
                    dataItem.Karta = int.TryParse(str[bc.NomrColumnOfKarta].Split(' ').Last(), NumberStyles.Any, ci, out int tempKarta) ? tempKarta : default;
                    
                    var deskr = str[bc.NomrColumnOfDescripton].Split('/')[0]?.ToUpper().Trim();
                    if (!string.IsNullOrEmpty(deskr))
                        dataItem.Descripton = deskr;
                    
                    dataItem.MCC = int.TryParse(str[bc.NomrColumnOfMCC], NumberStyles.Any, ci, out int tempMCC) ? tempMCC : default;
                    data.Add(dataItem);
                }
            }
        }
    }
}
