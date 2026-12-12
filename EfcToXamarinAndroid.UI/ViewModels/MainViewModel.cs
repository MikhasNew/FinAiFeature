
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Models;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using EfcToXamarinAndroid.UI.Components.Models;
using MudBlazor;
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
        private readonly IFilterService _filterService;
        private readonly IStatisticsService _statisticsService;
        private readonly IDataManagementService _dataManagementService;
        private readonly IImportExportService _importExportService;
        private readonly ISmsProcessingService _smsProcessingService;
        private readonly IItemOperationsService _itemOperationsService;
        private readonly IUIService _uiService;
        private readonly AppConfiguration _appConfiguration;

        public OperacionTyps CurentType { get; private set; }

        // Delegating filter properties
        public DateRange? ActiveDateRange => _filterService.ActiveDateRange;
        public decimal? ActiveMinAmount => _filterService.ActiveMinAmount;
        public decimal? ActiveMaxAmount => _filterService.ActiveMaxAmount;
        public string? ActiveDescription => _filterService.ActiveDescription;
        public string? ActiveMccDescription => _filterService.ActiveMccDescription;
        public string? ActiveTag => _filterService.ActiveTag;
        public string? ActiveGlobalSearch => _filterService.ActiveGlobalSearch;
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
        public decimal TotalIncome => _statisticsService.TotalIncome;
        public decimal TotalExpense => _statisticsService.TotalExpense;
        public Dictionary<string, decimal> ExpensesByCategory => _statisticsService.ExpensesByCategory;
        public int TotalTransactionsCount => _statisticsService.TotalTransactionsCount;
        public int TotalIncomeCount => _statisticsService.TotalIncomeCount;
        public int TotalExpenseCount => _statisticsService.TotalExpenseCount;
        public int FiltredTransactionsCount { get => _statisticsService.FiltredTransactionsCount; set => _statisticsService.FiltredTransactionsCount = value; }
        public decimal FiltredTransactionsSumm { get => _statisticsService.FiltredTransactionsSumm; set => _statisticsService.FiltredTransactionsSumm = value; }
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
                               string? description, string? mccDescription, string? tag, string? mcc = null,
                               bool showDuplicates = false, string? globalSearch = null)
        {
            _filterService.SetAdvancedFilters(range, minAmount, maxAmount, description, mccDescription, tag, mcc, showDuplicates, globalSearch);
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
            IQrCodeService qrCodeService,
            EfcToXamarinAndroid.Core.Diagnostics.IAppLogger? logger = null)
        {
            _uiService = uiService;
            _appConfiguration = ConfigurationManager.ConfigManager.BankConfigurationFromJson
                ?? throw new InvalidOperationException("Конфигурация приложения не загружена.");
            _filterService = new FilterService();
            _statisticsService = new StatisticsService(_filterService);
            _dataManagementService = new DataManagementService(_statisticsService);
            _importExportService = new ImportExportService(fileService, dataService, uiService, _appConfiguration, logger);
            _smsProcessingService = new SmsProcessingService(smsReader, permissionService, dataService, uiService, _appConfiguration, logger);
            _itemOperationsService = new ItemOperationsService(qrCodeService, logger);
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
                handler => _smsProcessingService.SubscribeToSmsReceived(handler));
        }

        public async Task ProcessSmsDataAsync()
        {
            await _smsProcessingService.ProcessSmsDataAsync();
            await RefreshData();
        }

        /// <summary>Web server-local debug label + honest refresh reporting (W2-22).</summary>
        public bool SmsAvailable => _smsProcessingService.SmsAvailable;
        public bool IsWebDebugHost => !_smsProcessingService.SmsAvailable;
        public int LastSmsProcessedCount => _smsProcessingService.LastProcessedCount;
        public bool SmsPermissionDenied => SmsAvailable && !_smsProcessingService.LastPermissionsGranted;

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

        /// <summary>Duplicate groups for preview/confirm before auto-resolve (W2-20).</summary>
        public List<DuplicateGroup> GetDuplicateGroupsPreview(DuplicateSeverity severity)
            => _dataManagementService.GetDuplicateGroupsPreview(severity);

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
            var result = _filterService.GetFilteredItems(AllItems, type, out int count, out decimal sum);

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

        public async Task UpdateItemValueAsync(
            int id,
            FinanceItem item,
            Receipt? receipt = null,
            string? pendingQrCode = null,
            bool learnSmsOperationType = false)
        {
            await _itemOperationsService.UpdateItemValueAsync(
                id, item, receipt, pendingQrCode, RefreshData, learnSmsOperationType);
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

        public bool TryGetMccCodeByDescription(string? description, int currentCode, out int code) =>
            _itemOperationsService.TryGetMccCodeByDescription(description, AllItems, MccCodes, out code, currentCode > 0 ? currentCode : null);

        public bool TryGetMccDescriptionByCode(int code, out string? description) =>
            _itemOperationsService.TryGetMccDescriptionByCode(code, AllItems, MccCodes, out description);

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
            _statisticsService.ApplyDefaultPeriod(
                _appConfiguration.DefaultPeriod,
                AllItems,
                range => _filterService.SetDateRange(range));
        }
    }
}
