
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Models;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.MigrationsHelper.Migrations;
using Microsoft.AspNetCore.Components.Web.Virtualization;

using EfcToXamarinAndroid.UI.Components.Models;



using MudBlazor;
using PermissionStatus = EfcToXamarinAndroid.Core.Services.PermissionStatus;
using EfcToXamarinAndroid.Core.Enums;

namespace EfcToXamarinAndroid.Core.ViewModels
{
    public enum DuplicateSeverity
    {
        All,
        RedOnly,
        RedAndOrange
    }

    /// <summary>
    /// Основная ViewModel приложения, управляющая бизнес-логикой и состоянием UI.
    /// </summary>
    public class MainViewModel : IDisposable
    {
        private readonly ISmsReader _smsReader;
        private readonly IFileService _fileService;
        private readonly IDataService _dataService;
        private readonly IUIService _uiService;
        private readonly IPermissionService _permissionService;
        private readonly IQrCodeService _qrCodeService;
        private readonly IFilterService _filterService;
        private readonly IStatisticsService _statisticsService;
        private readonly IDataManagementService _dataManagementService;
        private readonly IImportExportService _importExportService;
        private readonly ISmsProcessingService _smsProcessingService;
        private readonly IItemOperationsService _itemOperationsService;
        private readonly AppConfiguration _appConfiguration;

        public OperacionTyps CurentType { get; private set; }

        // Delegating filter properties
        public DateRange? ActiveDateRange => _filterService.ActiveDateRange;
        public decimal? ActiveMinAmount => _filterService.ActiveMinAmount;
        public decimal? ActiveMaxAmount => _filterService.ActiveMaxAmount;
        public string? ActiveDescription => _filterService.ActiveDescription;
        public string? ActiveMccDescription => _filterService.ActiveMccDescription;
        public string? ActiveTag => _filterService.ActiveTag;
        public bool ActiveShowDuplicates => _filterService.ActiveShowDuplicates;
        public bool IsAdvancedFilterActive => _filterService.IsAdvancedFilterActive;
        public bool IsFiltred => _filterService.IsAdvancedFilterActive;


        public Dictionary<int, string> MccCodes =>
            MccConfigurationManager.ConfigManager.MccConfigurationFromJson;
        public List<FinanceItem> AllItems 
        { 
            get => _dataManagementService.AllItems; 
            private set => _dataManagementService.AllItems = value; 
        }
        public Dictionary<OperacionTyps, List<FinanceItem>> FilteredItems => _dataManagementService.FilteredItems;

        #region Статистические свойства (делегирование)
        public FlowStatisticsDto FlowStats => _statisticsService.FlowStats;
        public DynamicsStatisticsDto DynamicsStats => _statisticsService.DynamicsStats;
        public DynamicsStatisticsDto CategoryStats => _statisticsService.CategoryStats;
        public PredictionStatisticsDto PredictionStats => _statisticsService.PredictionStats;
        public TabStatisticsDto CurrentStats => _statisticsService.CurrentStats;
        public string DynamicsGroupingTitle => _statisticsService.DynamicsGroupingTitle;
        public double ChartYAxisMax => _statisticsService.ChartYAxisMax;
        public double AvgIncome => _statisticsService.AvgIncome;
        public double AvgExpense => _statisticsService.AvgExpense;
        public double MaxIncome => _statisticsService.MaxIncome;
        public double MaxExpense => _statisticsService.MaxExpense;
        public float TotalIncome => _statisticsService.TotalIncome;
        public float TotalExpense => _statisticsService.TotalExpense;
        public Dictionary<string, float> ExpensesByCategory => _statisticsService.ExpensesByCategory;
        public int TotalTransactionsCount => _statisticsService.TotalTransactionsCount;
        public int TotalIncomeCount => _statisticsService.TotalIncomeCount;
        public int TotalExpenseCount => _statisticsService.TotalExpenseCount;
        public Dictionary<OperacionTyps, OperationTypeStatistics> StatisticsByOperationType { get; private set; } = new();
        public int FiltredTransactionsCount { get => _statisticsService.FiltredTransactionsCount; set => _statisticsService.FiltredTransactionsCount = value; }
        public float FiltredTransactionsSumm { get => _statisticsService.FiltredTransactionsSumm; set => _statisticsService.FiltredTransactionsSumm = value; }
        #endregion

        #region Методы фильтров (делегирование)
        /// <summary>
        /// Устанавливает период фильтрации.
        /// </summary>
        public void SetDateRange(DateRange? range) => _filterService.SetDateRange(range);

        /// <summary>
        /// Устанавливает минимальную сумму фильтра.
        /// </summary>
        public void SetMinAmount(decimal? min) => _filterService.SetMinAmount(min);

        /// <summary>
        /// Устанавливает максимальную сумму фильтра.
        /// </summary>
        public void SetMaxAmount(decimal? max) => _filterService.SetMaxAmount(max);

        /// <summary>
        /// Устанавливает MCC код фильтра.
        /// </summary>
        public void SetMcc(string? mcc) => _filterService.SetMcc(mcc);

        /// <summary>
        /// Применяет все фильтры одновременно.
        /// </summary>
        public void SetAdvancedFilters(DateRange? range, decimal? minAmount, decimal? maxAmount,
                               string? description, string? mccDescription, string? tag, string? mcc = null, bool showDuplicates = false)
        {
            _filterService.SetAdvancedFilters(range, minAmount, maxAmount, description, mccDescription, tag, mcc, showDuplicates);
        }

        /// <summary>
        /// Сбрасывает фильтры.
        /// </summary>
        public void ClearAdvancedFilters()
        {
            _filterService.ClearAdvancedFilters(ApplyDefaultPeriod);
        }
        #endregion

        public event EventHandler? DataUpdated;
        public event EventHandler? DataFiltred
        {
            add => _filterService.DataFiltred += value;
            remove => _filterService.DataFiltred -= value;
        }

        public MainViewModel(
            ISmsReader smsReader,
            IFileService fileService,
            IDataService dataService,
            IUIService uiService,
            IPermissionService permissionService,
            IQrCodeService qrCodeService)
        {
            _smsReader = smsReader;
            _fileService = fileService;
            _dataService = dataService;
            _uiService = uiService;
            _permissionService = permissionService;
            _qrCodeService = qrCodeService;
            _filterService = new FilterService();
            _statisticsService = new StatisticsService(_filterService);
            _dataManagementService = new DataManagementService(_statisticsService);
            _importExportService = new ImportExportService(_fileService, _dataService, _uiService, _appConfiguration);
            _smsProcessingService = new SmsProcessingService(_smsReader, _permissionService, _dataService, _uiService, _appConfiguration);
            _itemOperationsService = new ItemOperationsService(_qrCodeService);
            var configManager = EfcToXamarinAndroid.Core.Configs.ManagerCore.ConfigurationManager.ConfigManager;
            _appConfiguration = configManager.BankConfigurationFromJson;
        }

        public async Task InitializeAsync()
        {
            await _smsProcessingService.InitializeAsync(
                LoadFinanceItemsAsync,
                RefreshData,
                handler => {
                    DatesRepositorio.PaymentsChanged += handler;
                    DatesRepositorio.DepositsChanged += handler;
                    DatesRepositorio.CashsChanged += handler;
                    DatesRepositorio.UnreachableChanged += handler;
                },
                handler => _smsReader.SmsReceived += handler);
        }

        public async Task ProcessSmsDataAsync()
        {
            await _smsProcessingService.ProcessSmsDataAsync();
            await RefreshData();
        }

        public async Task<bool> CheckPermissionsAsync()
        {
            return await _smsProcessingService.CheckPermissionsAsync();
        }

        private async Task RefreshData()
        {
            await LoadFinanceItemsAsync();
            if (_appConfiguration?.DefaultPeriod == DisplayPeriod.Auto)
            {
                ApplyDefaultPeriod();
            }
        }

        public async Task LoadFinanceItemsAsync()
        {
            await _dataManagementService.LoadFinanceItemsAsync(() => _statisticsService.UpdateStatistics(AllItems));
            UpdateFilteredCache();
        }

        public async Task DeleteTransactionsAsync(IEnumerable<int> ids)
        {
            await _dataManagementService.DeleteTransactionsAsync(
                ids,
                () => UpdateFilteredCache(),
                () => _statisticsService.UpdateStatistics(AllItems),
                () => DataUpdated?.Invoke(this, EventArgs.Empty));
        }

        public async Task<int> AutoResolveDuplicatesAsync(DuplicateSeverity severity)
        {
            return await _dataManagementService.AutoResolveDuplicatesAsync(
                severity,
                async (ids) => await DeleteTransactionsAsync(ids),
                () => DataUpdated?.Invoke(this, EventArgs.Empty));
        }

        private void UpdateFilteredCache()
        {
            _dataManagementService.UpdateFilteredCache();
        }

        private void UpdateStatistics()
        {
            _statisticsService.UpdateStatistics(AllItems);
        }

        private async void OnDataChanged(object? sender, EventArgs e)
        {
            await RefreshData();
        }

        public IEnumerable<FinanceItem> GetFilteredItems(OperacionTyps type)
        {
            CurentType = type;
            var result = _filterService.GetFilteredItems(AllItems, type, out int count, out float sum);

            FiltredTransactionsCount = count;
            FiltredTransactionsSumm = sum;

            _dataManagementService.SetCurrentFilteredList(result.ToList());
            return result;
        }

        /// <summary>
        /// Пересчитывает все статистики на основе текущего отфильтрованного списка.
        /// Вызывается с debouncing из UI для оптимизации производительности.
        /// </summary>
        public async Task RecalculateStatisticsAsync()
        {
            var currentList = _dataManagementService.GetCurrentFilteredList();
            await _statisticsService.RecalculateStatisticsAsync(
                currentList,
                _filterService.ActiveDateRange,
                CurentType,
                AllItems);
        }

        [Obsolete("Use RecalculateStatisticsAsync")]
        public void RecalculateStatistics()
        {
             _ = RecalculateStatisticsAsync();
        }
        
        public IEnumerable<string?> GetDeskriptions(OperacionTyps type)
        {
            if (FilteredItems.TryGetValue(type, out var deskrList))
            {
                var deskrps = deskrList.Select(x => x.Description).Distinct();
                if (deskrps != null)
                    return deskrps;
            }

            return Enumerable.Empty<string>();

        }

        public async Task ProcessPdfFileAsync(string filePath)
        {
            await _importExportService.ProcessPdfFileAsync(filePath, RefreshData);
        }

        public async Task ExportDataAsync()
        {
            await _importExportService.ExportDataAsync();
        }

        public async Task ImportDataAsync()
        {
            try
            {
                await _importExportService.ImportDataAsync(RefreshData, (imported, total) => $"Импортировано {imported} записей. Всего: {AllItems.Count}");
            }
            catch (Exception ex)
            {
                await _uiService.ShowToastAsync($"Ошибка импорта данных: {ex.Message}");
            }
        }

        public async Task ImportPdfAsync()
        {
            await _importExportService.ImportPdfAsync(RefreshData);
        }

        public async Task ClearDatabaseAsync()
        {
            await _importExportService.ClearDatabaseAsync(RefreshData);
        }

        public async Task UpdateItemValueAsync(int id, FinanceItem item, Receipt? receipt = null, string? pendingQrCode = null)
        {
            DataItem dataItem = new DataItem(item.OperationType, item.Date);

            dataItem.Sum = item.Sum;
            dataItem.Descripton = item.Description;
            dataItem.Title = item.Title;
            dataItem.MccDeskription = item.MccDescription;
            dataItem.MCC = item.MCC;
            dataItem.UnreachableText = item.UnreachableText;
            dataItem.IsNewDataItem = item.IsNewDataItem;
            dataItem.Balance = item.Balance;
            dataItem.PendingQrCode = pendingQrCode; // Сохраняем QR-код для повторной проверки

            int dataItemId = id;

            if (id == 0)
            {
                // Note: AddDatas works with a list and internally updates items... 
                // But AddDatas implementation in Repositorio is a bit complex with dedup.
                // However, the 'newDataItems' list handling suggests it updates specific properties.
                // The critical part is obtaining the ID of the newly inserted item. 
                // DatesRepositorio.AddDatas does NOT return the ID directly easily.

                // Workaround: We set a unique temporary ID (HashId) or use the object reference if possible, 
                // but AddDatas creates NEW objects. 

                // Better approach: We rely on the fact that AddDatas will add it to DataItems list. 
                // We can find it by HashId or similar properties.
                if (receipt != null)
                {
                    dataItem.Date = receipt.ReceiptDate;
                }
                await DatesRepositorio.AddDatas(new List<DataItem> { dataItem });
                await RefreshData();
                
                // Find the item we just added. 
                // Assumptions: exact Sum, Date, Description match.
                var addedItem = DatesRepositorio.DataItems
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefault(x => 
                        x.Sum == dataItem.Sum && 
                        x.Date == dataItem.Date &&
                        x.Descripton == dataItem.Descripton);
                        
                if (addedItem != null)
                {
                    dataItemId = addedItem.Id;
                }
            }
            else
            {
                await DatesRepositorio.UpdateItemValue(id, dataItem);
            }

            if (receipt != null && dataItemId != 0)
            {
                receipt.DataItemId = dataItemId;
                await DatesRepositorio.SaveReceiptAsync(receipt);
            }
        }

        public async Task<bool> RetryReceiptAsync(FinanceItem item)
        {
            if (string.IsNullOrEmpty(item.PendingQrCode)) return false;

            try 
            {
                var data = EfcToXamarinAndroid.Core.Parsers.FnsQrParser.Parse(item.PendingQrCode);
                if (string.IsNullOrEmpty(data.TransactionCode)) return false;

                // Use date from QR or from item
                var dateToUse = data.Date ?? item.Date;
                
                var receipt = await _qrCodeService.GetReceiptByTransactionCodeAsync(dateToUse, data.TransactionCode);
                if (receipt != null)
                {
                    // Update item properties from receipt
                    item.Sum = receipt.TotalSum;
                    item.Description = receipt.Subject;
                    item.PendingQrCode = null; // Clear pending code
                    
                    // Save changes to DataItem
                    await UpdateItemValueAsync(item.Id, item, receipt, null);
                    await RefreshData();
                    return true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RetryReceiptAsync Error: {ex.Message}");
            }
            return false;
        }
        public async Task<FinanceItem> GetFinItem(int id)
        {
            var item = await DatesRepositorio.GetDataItem(id);
            var finItem = new FinanceItem
            {
                Id = item.Id,
                Date = item.Date,
                Sum = item.Sum,
                Description = item.Descripton,
                Title = item.Title,
                MccDescription = item.MccDeskription,
                MCC = item.MCC,
                UnreachableText = item.UnreachableText,
                OperationType = item.OperacionTyp,
                IsNewDataItem = item.IsNewDataItem,
                Balance = item.Balance,
                PendingQrCode = item.PendingQrCode
            };
            return finItem;
        }

        public async Task ResetFinItem(FinanceItem item)
        {
            var oldItem = await DatesRepositorio.GetDataItem(item.Id);

            item.Id = oldItem.Id;
            item.Date = oldItem.Date;
            item.Sum = oldItem.Sum;
            item.Description = oldItem.Descripton;
            item.Title = oldItem.Title;
            item.MccDescription = oldItem.MccDeskription;
            item.MCC = oldItem.MCC;
            item.UnreachableText = oldItem.UnreachableText;
            item.OperationType = oldItem.OperacionTyp;
            item.IsNewDataItem = oldItem.IsNewDataItem;
            item.Balance = oldItem.Balance;
            item.PendingQrCode = oldItem.PendingQrCode;

        }

        public async Task<List<string>> GetTags()
        {
            return DatesRepositorio.GetTags();
        }
        public IEnumerable<int> GetMccCodes(OperacionTyps type)
        {
            if (FilteredItems.TryGetValue(type, out var mccList))
            {
                var mccs = mccList.Select(x => x.MCC).Distinct();
                if (mccs != null)
                    return mccs;
            }

            return Enumerable.Empty<int>();

        }
        public IEnumerable<string> GetMccDeskriptons(OperacionTyps type)
        {
            if (FilteredItems.TryGetValue(type, out var mccDiskrList))
            {
                var mccDs = mccDiskrList.Select(x => x.MccDescription).Distinct();
                if (mccDs != null)
                    return mccDs;
            }

            return Enumerable.Empty<string>();

        }

        public int GetMccCodesByDeskription(string type)
        {
            var deskr = AllItems.FirstOrDefault(x => x.MccDescription == type);
            if (deskr != null)
                return deskr.MCC;
            else
               return MccCodes.FirstOrDefault(x => x.Value == type).Key;
        }
        public string GetMccDeskriptonsByCode(int type)
        {
            var deskr = AllItems.FirstOrDefault(x => x.MCC == type);
            if (deskr!=null)
                return deskr.MccDescription??string.Empty;
            else
                return MccCodes.FirstOrDefault(x => x.Key == type).Value;
        }

        public async ValueTask<ItemsProviderResult<FinanceItem>> GetFinanceItemsProvider(ItemsProviderRequest request, OperacionTyps filterType)
        {
            return await _dataManagementService.GetFinanceItemsProvider(request, filterType, GetFilteredItems);
        }

        /// <summary>
        /// Освобождает ресурсы и отписывается от событий, чтобы предотвратить утечки памяти.
        /// </summary>
        public void Dispose()
        {
            _smsProcessingService.Dispose();

            DatesRepositorio.PaymentsChanged -= OnDataChanged;
            DatesRepositorio.DepositsChanged -= OnDataChanged;
            DatesRepositorio.CashsChanged -= OnDataChanged;
            DatesRepositorio.UnreachableChanged -= OnDataChanged;
        }

        private void ApplyDefaultPeriod()
        {
            var period = _appConfiguration.DefaultPeriod;
            DateTime end = DateTime.Now.Date;
            DateTime start = end;

            if (period == DisplayPeriod.Auto)
            {
                // Auto Logic
                if (!AllItems.Any())
                {
                    period = DisplayPeriod.Week; // Fallback for new users
                }
                else
                {
                    var firstDate = AllItems.Min(x => x.Date).Date;
                    var totalDays = (end - firstDate).TotalDays;

                    // "When it's possible to compare months" -> roughly > 2 months (60 days)
                    if (totalDays < 60)
                    {
                        period = DisplayPeriod.Week;
                    }
                    else if (totalDays < 180) // < 6 months
                    {
                        period = DisplayPeriod.Month;
                    }
                    else if (totalDays < 365) // < 1 year
                    {
                        period = DisplayPeriod.HalfYear;
                    }
                    else
                    {
                        period = DisplayPeriod.Year;
                    }
                }
            }

            switch (period)
            {
                case DisplayPeriod.Week:
                    start = end.AddDays(-6); // Last 7 days including today
                    break;
                case DisplayPeriod.Month:
                    start = new DateTime(end.Year, end.Month, 1);
                    break;
                case DisplayPeriod.HalfYear:
                    start = end.AddMonths(-6);
                    break;
                case DisplayPeriod.Year:
                    start = new DateTime(end.Year, 1, 1);
                    break;
                case DisplayPeriod.All:
                    SetDateRange(null);
                    return;
                case DisplayPeriod.Auto: // Should be resolved above, but needed for compiler/fallback
                    start = end.AddDays(-6);
                    break;
            }

            SetDateRange(new DateRange(start, end));
        }
    }
}


