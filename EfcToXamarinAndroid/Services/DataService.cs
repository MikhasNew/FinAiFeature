// EfcToXamarinAndroid.Core/Services/DataService.cs
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Parsers;

namespace EfcToXamarinAndroid.Core.Services
{
    public class DataService : IDataService
    {
        public async Task<List<DataItem>> ParseSmsToDataItemsAsync(List<Sms> smsList, List<BankConfiguration> bankConfigurations)
        {
            var parser = new SmsTransactionParser();
            return await parser.ParseAsync(smsList, bankConfigurations);
        }

        public async Task<List<DataItem>> ParsePdfToDataItemsAsync(string filePath, List<BankConfiguration> bankConfigurations)
        {
            var parser = new PdfBankReportParser();
            return await parser.ParseAsync(filePath, bankConfigurations);
        }

        public async Task<List<DataItem>> ParseXmlToDataItemsAsync(string filePath)
        {
            var serializer = new SerializarionToXml();
            var items = serializer.DeserializeFile(filePath);
            if (items == null) return null;
            return await Task.FromResult(items.ToList() ?? new List<DataItem>());
        }

        public async Task<bool> SaveDataItemsToXmlAsync(string filePath)
        {
            // Full backup incl. receipts + obligations via DTO graph (W2-13).
            try
            {
                await BackupService.ExportAsync(Repository.DatesRepositorio.DbFullPath, filePath);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}