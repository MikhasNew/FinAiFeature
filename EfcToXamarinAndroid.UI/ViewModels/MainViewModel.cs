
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
            await _itemOperationsService.UpdateItemValueAsync(id, item, receipt, pendingQrCode, RefreshData);
        }

        public async Task<bool> RetryReceiptAsync(FinanceItem item)
        {
            return await _itemOperationsService.RetryReceiptAsync(item, RefreshData);
        }

        public async Task<FinanceItem> GetFinItem(int id) => await _itemOperationsService.GetFinItem(id);

        public async Task ResetFinItem(FinanceItem item) => await _itemOperationsService.ResetFinItem(item);

        public async Task<List<string>> GetTags() => await _itemOperationsService.GetTags();
        
        public IEnumerable<int> GetMccCodes(OperacionTyps type) => _itemOperationsService.GetMccCodes(type, FilteredItems);
        
        public IEnumerable<string> GetMccDeskriptons(OperacionTyps type) => _itemOperationsService.GetMccDeskriptons(type, FilteredItems);

        public int GetMccCodesByDeskription(string type) => _itemOperationsService.GetMccCodesByDeskription(type, AllItems, MccCodes);
        
        public string GetMccDeskriptonsByCode(int type) => _itemOperationsService.GetMccDeskriptonsByCode(type, AllItems, MccCodes);

        public IEnumerable<string?> GetDeskriptions(OperacionTyps type) => _itemOperationsService.GetDeskriptions(type, FilteredItems);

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


