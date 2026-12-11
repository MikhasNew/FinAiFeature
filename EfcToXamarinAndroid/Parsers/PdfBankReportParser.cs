using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
        /// <summary>Whitespace-insensitive header comparison (W2-17/§5.12 finding):
        /// real statements embed line breaks in header cells ("Номер\nкарты").</summary>
        public static string NormalizeHeader(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (!char.IsWhiteSpace(ch) && ch != '\u00A0' && ch != '\u202F')
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        public static bool HeaderMatches(string? cellText, string? templateFirstColumn)
            => string.Equals(
                NormalizeHeader(cellText),
                NormalizeHeader(templateFirstColumn),
                StringComparison.OrdinalIgnoreCase);

        public async Task<List<DataItem>> ParseAsync(string filePath, List<BankConfiguration> bankConfigurations)
        {
            var data = new List<DataItem>();
            if (string.IsNullOrWhiteSpace(filePath) || bankConfigurations == null || bankConfigurations.Count == 0) return data;

            var candidates = bankConfigurations
                .Where(c => c.PdfReportTemplate != null)
                .ToList();
            if (candidates.Count == 0) return data;

            // template -> raw rows, filled by matching each table's header
            // (whitespace-normalized) and column count against ALL templates,
            // not just configs[0] (W2-17).
            var rowsByConfig = candidates.ToDictionary(c => c, _ => new List<string[]>());

            await Task.Run(() =>
            {
                using (var document = PdfDocument.Open(filePath, new ParsingOptions() { ClipPaths = true }))
                {
                    for (int i = 1; i <= document.NumberOfPages; i++)
                    {
                        var page = ObjectExtractor.Extract(document, i);
                        IExtractionAlgorithm ea = new SpreadsheetExtractionAlgorithm();
                        IReadOnlyList<Table> tables = ea.Extract(page);

                        foreach (var table in tables)
                        {
                            if (table.Rows.Count == 0) continue;
                            var headerCell = table.Rows[0][0]?.ToString() ?? string.Empty;
                            var config = candidates.FirstOrDefault(c =>
                                c.PdfReportTemplate.CollamnCount == table.ColumnCount &&
                                HeaderMatches(headerCell, c.PdfReportTemplate.FirstColumnName));
                            if (config == null) continue;

                            var collCount = table.ColumnCount;
                            var rows = rowsByConfig[config];
                            for (int k = 1; k < table.Cells.Count / collCount; k++)
                            {
                                var pr = table.Cells.Skip(collCount * k).Take(collCount).Select(x => x.GetText()).ToArray();
                                rows.Add(pr);
                            }
                        }
                    }
                }
            });

            foreach (var (config, rows) in rowsByConfig)
            {
                if (rows.Count == 0) continue;
                PdfToDataItems(rows, config, data);
            }

            return data;
        }

        private void PdfToDataItems(List<string[]> rawRows, BankConfiguration config, List<DataItem> data)
        {
            var bc = config.PdfReportTemplate;

            foreach (var str in rawRows)
            {
                if (str.Length <= Math.Max(bc.NomrColumnOfSum, bc.NomrColumnOfDate)) continue;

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
                    dataItem.Sum = MoneyParser.ParseOrZero(str[bc.NomrColumnOfSum]);
                    dataItem.Balance = MoneyParser.ParseOrZero(str[bc.NomrColumnOfBalance]);
                    dataItem.Karta = int.TryParse(str[bc.NomrColumnOfKarta].Split(' ').Last(), NumberStyles.Any, CultureInfo.InvariantCulture, out int tempKarta) ? tempKarta : default;

                    var deskr = str[bc.NomrColumnOfDescripton].Split('/')[0]?.ToUpper().Trim();
                    if (!string.IsNullOrEmpty(deskr))
                        dataItem.Descripton = deskr;

                    dataItem.MCC = int.TryParse(str[bc.NomrColumnOfMCC], NumberStyles.Any, CultureInfo.InvariantCulture, out int tempMCC) ? tempMCC : default;
                    data.Add(dataItem);
                }
            }
        }
    }
}
