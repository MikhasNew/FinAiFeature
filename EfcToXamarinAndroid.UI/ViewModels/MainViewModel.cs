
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
        public List<FinanceItem> AllItems { get; private set; } = [];
        public Dictionary<OperacionTyps, List<FinanceItem>> FilteredItems { get; private set; } = new();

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
            var configManager = EfcToXamarinAndroid.Core.Configs.ManagerCore.ConfigurationManager.ConfigManager;
            _appConfiguration = configManager.BankConfigurationFromJson;
        }

        public async Task InitializeAsync()
        {
            try
            {
                _smsReader.SmsReceived += _smsReader_SmsReceived;
                
                // Запрашиваем разрешения уровня платформы
                await CheckPermissionsAsync();

                // Инициализация БД и загрузка данных
                await DatesRepositorio.SetDatasFromDB();  // EF Core

                // Первичное сканирование SMS (если есть конфигурация)
                if (_appConfiguration?.Banks != null)
                {
                    await ProcessSmsDataAsync();
                    // Запускаем прослушивание новых SMS
                    _smsReader.StartListening(_appConfiguration.Banks);
                }

                await LoadFinanceItemsAsync();            // Преобразование DataItem -> FinanceItem
                
                // Применяем период отображения по умолчанию
                ApplyDefaultPeriod();

                // Подписываемся на статические события через именованный метод, чтобы можно было отписаться
                DatesRepositorio.PaymentsChanged += OnDataChanged;
                DatesRepositorio.DepositsChanged += OnDataChanged;
                DatesRepositorio.CashsChanged += OnDataChanged;
                DatesRepositorio.UnreachableChanged += OnDataChanged;
            }
            catch (Exception ex)
            {
                // Логируем ошибку, но не даем приложению упасть намертво
                System.Diagnostics.Debug.WriteLine($"InitializeAsync Error: {ex}");
                await _uiService.ShowToastAsync($"Ошибка при запуске: {ex.Message}");
            }
        }

        // Обработчик изменений в репозитории
        private async void OnDataChanged(object? sender, EventArgs e)
        {
            await RefreshData();
        }

        private async Task RefreshData() 
        {
            await LoadFinanceItemsAsync();
            // Re-apply default period if it's set to Auto to include new potentially older data
            if (_appConfiguration?.DefaultPeriod == DisplayPeriod.Auto)
            {
                ApplyDefaultPeriod();
            }
        }


        public async Task LoadFinanceItemsAsync()
        {
            var data = DatesRepositorio.DataItems ?? [];
            _currentFilteredList = new(); // Invalidate cache to force list refresh everywhere

            AllItems = data
                .Select(item => new FinanceItem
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
                    IsPotentialDuplicate = item.IsPotentialDuplicate,
                    DuplicateScore = item.DuplicateScore,
                    Balance = item.Balance,
                    PendingQrCode = item.PendingQrCode
                })
                .OrderByDescending(x => x.Date)
                .ToList();

            UpdateFilteredCache();
            UpdateStatistics();
            DataUpdated?.Invoke(this, EventArgs.Empty);
            await Task.CompletedTask;
        }

        /// <summary>
        /// Deletes multiple transactions by their IDs with optimistic local update.
        /// </summary>
        public async Task DeleteTransactionsAsync(IEnumerable<int> ids)
        {
            var idSet = ids.ToHashSet();
            
            // 1. Optimistic local update - remove from AllItems immediately
            AllItems = AllItems.Where(x => !idSet.Contains(x.Id)).ToList();
            UpdateFilteredCache();
            UpdateStatistics();
            DataUpdated?.Invoke(this, EventArgs.Empty);

            // 2. Background: delete from Repository/DB
            foreach (var id in idSet)
            {
                var dataItem = DatesRepositorio.DataItems.FirstOrDefault(x => x.Id == id);
                if (dataItem != null)
                {
                    await DatesRepositorio.DeleteItem(dataItem);
                }
            }
        }

        /// <summary>
        /// Автоматически удаляет дубликаты на основе переданного уровня "жесткости"
        /// Оставляет только одну, самую информативную или старую запись из обнаруженной группы дубликатов.
        /// </summary>
        /// <returns>Количество удаленных транзакций</returns>
        public async Task<int> AutoResolveDuplicatesAsync(DuplicateSeverity severity)
        {
            var duplicates = DatesRepositorio.DataItems
                .Where(x => x.IsPotentialDuplicate)
                .OrderBy(x => x.Date)
                .ToList();

            var toDeleteIds = new HashSet<int>();
            var keepingIds = new HashSet<int>();

            for (int i = 0; i < duplicates.Count; i++)
            {
                var current = duplicates[i];

                // Проверяем, подходит ли по severity
                bool meetsSeverity = severity switch
                {
                    DuplicateSeverity.RedOnly => current.DuplicateScore >= 0.8,
                    DuplicateSeverity.RedAndOrange => current.DuplicateScore >= 0.4,
                    _ => true
                };

                // Если уже решили удалить или сохранить – пропускаем
                if (toDeleteIds.Contains(current.Id) || keepingIds.Contains(current.Id) || !meetsSeverity)
                    continue;

                var currentGroup = new List<DataItem> { current };

                for (int j = i + 1; j < duplicates.Count; j++)
                {
                    var next = duplicates[j];

                    if (toDeleteIds.Contains(next.Id) || keepingIds.Contains(next.Id)) 
                        continue;

                    var diffMinutes = Math.Abs((next.Date - current.Date).TotalMinutes);
                    if (diffMinutes > 5) // Ограничение скользящего окна
                        break;

                    bool isSumMatch = (next.Sum == current.Sum || next.OldSum == current.Sum || next.Sum == current.OldSum);

                    if (isSumMatch)
                    {
                        currentGroup.Add(next);
                    }
                }

                // Из группы выбираем одну "лучшую" запись
                if (currentGroup.Count > 1)
                {
                    var itemToKeep = currentGroup
                        .OrderByDescending(x => x.Receipt != null)
                        .ThenByDescending(x => !string.IsNullOrEmpty(x.PendingQrCode))
                        .ThenByDescending(x => !string.IsNullOrEmpty(x.MccDeskription))
                        .ThenBy(x => x.Date)
                        .First();

                    keepingIds.Add(itemToKeep.Id);

                    foreach (var item in currentGroup.Where(x => x.Id != itemToKeep.Id))
                    {
                        toDeleteIds.Add(item.Id);
                    }
                }
            }

            if (toDeleteIds.Any())
            {
                await DeleteTransactionsAsync(toDeleteIds);
                // Запускаем поиск заново, чтобы пересчитать статусы дубликатов у оставшихся
                DatesRepositorio.ClearDuplicateFlags();
                DatesRepositorio.SearchDuplicate();
                await LoadFinanceItemsAsync();
            }

            return toDeleteIds.Count;
        }

        private void UpdateFilteredCache()
        {
            FilteredItems.Clear();
            foreach (OperacionTyps type in Enum.GetValues(typeof(OperacionTyps)))
            {
                FilteredItems[type] = AllItems
                    .Where(f => f.OperationType.ToString() == type.ToString())
                    .ToList();
            }

        }

        /// <summary>
        /// Вычисляет и обновляет статистические показатели на основе текущего списка всех операций.
        /// </summary>
        private void UpdateStatistics()
        {
            _statisticsService.UpdateStatistics(AllItems);
        }

        public IEnumerable<FinanceItem> GetFilteredItems(OperacionTyps type)
        {
            CurentType = type;
            var result = _filterService.GetFilteredItems(AllItems, type, out int count, out float sum);

            // Обновляем базовые счетчики
            FiltredTransactionsCount = count;
            FiltredTransactionsSumm = sum;

            _currentFilteredList = result.ToList();
            return result;
        }

        /// <summary>
        /// Пересчитывает все статистики на основе текущего отфильтрованного списка.
        /// Вызывается с debouncing из UI для оптимизации производительности.
        /// </summary>
        public async Task RecalculateStatisticsAsync()
        {
            await _statisticsService.RecalculateStatisticsAsync(
                _currentFilteredList,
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

        private async void _smsReader_SmsReceived(object? sender, Sms sms)
        {
            try
            {
                var smsList = new List<Sms>() { sms };
                var dataItems = await _dataService.ParseSmsToDataItemsAsync(smsList, _appConfiguration.Banks);
                if (dataItems?.Any() == true)
                {
                    await DatesRepositorio.AddDatas(dataItems);
                    await RefreshData(); // Update UI and highlight new items
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка при обработке полученного SMS: {ex.Message}");
            }
        }

        public async Task ProcessSmsDataAsync()
        {
            var smsList = await _smsReader.GetAllSmsAsync(_appConfiguration.Banks);
            var dataItems = await _dataService.ParseSmsToDataItemsAsync(smsList, _appConfiguration.Banks);

            if (dataItems?.Any() == true)
            {
                await DatesRepositorio.AddDatas(dataItems);
                await RefreshData(); // Update UI and highlight new items
            }
        }

        public async Task ProcessPdfFileAsync(string filePath)
        {
            try
            {
                var configManager = EfcToXamarinAndroid.Core.Configs.ManagerCore.ConfigurationManager.ConfigManager;
                var configuration = configManager.BankConfigurationFromJson;

                var dataItems = await _dataService.ParsePdfToDataItemsAsync(filePath, configuration.Banks);
                await DatesRepositorio.AddDatas(dataItems);
                await RefreshData(); // Update UI and highlight new items

                await _uiService.ShowToastAsync($"Файл обработан. Найдено транзакций: {dataItems.Count}.");
            }
            catch (Exception ex)
            {
                await _uiService.ShowToastAsync("Произошла ошибка при обработке файла.");
            }
        }

        public async Task ExportDataAsync()
        {
            try
            {
                var downloadsPath = await _fileService.PickFolderAsync();
                if (string.IsNullOrEmpty(downloadsPath))
                {
                    await _uiService.ShowToastAsync("Экспорт отменен.");
                    return;
                }

                var fileName = $"FinReport{DateTime.Now:yyyy_MM_dd_HH_mm_ss}.xml";
                var filePath = System.IO.Path.Combine(downloadsPath, fileName);

                var success = await _dataService.SaveDataItemsToXmlAsync(filePath);

                if (success)
                {
                    await _uiService.ShowToastAsync($"Данные экспортированы в {fileName}");
                }
                else
                {
                    await _uiService.ShowToastAsync("Ошибка экспорта данных.");
                }
            }
            catch (Exception ex)
            {
                await _uiService.ShowToastAsync("Ошибка экспорта данных.");
            }
        }

        public async Task ImportDataAsync()
        {
            try
            {
                var filePath = await _fileService.PickFileAsync("Выберите файл для импорта", [".xml"]);
                if (!string.IsNullOrEmpty(filePath))
                {
                    var dataItems = await _dataService.ParseXmlToDataItemsAsync(filePath);
                    if (dataItems != null && dataItems.Any())
                    {
                        var success = await DatesRepositorio.AddDatas(dataItems.ToList());
                        if (success)
                        {
                            await RefreshData();
                            await _uiService.ShowToastAsync($"Импортировано {dataItems.Count} записей. Всего: {AllItems.Count}");
                        }
                        else
                        {
                            await _uiService.ShowToastAsync("Ошибка: Не удалось сохранить данные в базу (БД заблокирована или ошибка записи).");
                        }
                    }
                    else if (dataItems != null)
                    {
                         await _uiService.ShowToastAsync("Файл прочитан, но записей не найдено (возможно, пустой или дубликаты).");
                    }
                    else
                    {
                         await _uiService.ShowToastAsync("Ошибка: Не удалось парсить файл (неверный формат).");
                    }
                }
                else
                {
                    await _uiService.ShowToastAsync("Импорт отменен.");
                }
            }
            catch (Exception ex)
            {
                await _uiService.ShowToastAsync($"Ошибка импорта данных: {ex.Message}");
            }
        }

        public async Task ImportPdfAsync()
        {
            try
            {
                var filePath = await _fileService.PickFileAsync("Выберите PDF файл для импорта", [".pdf"]);
                if (!string.IsNullOrEmpty(filePath))
                {
                    await ProcessPdfFileAsync(filePath);
                    await RefreshData();
                }
                else
                {
                    await _uiService.ShowToastAsync("Импорт отменен.");
                }
            }
            catch (Exception ex)
            {
                await _uiService.ShowToastAsync("Ошибка импорта PDF.");
            }
        }

        public async Task ClearDatabaseAsync()
        {
            var confirmed = await _uiService.ShowConfirmationDialogAsync(
                "Очистка базы данных",
                "Данное действие приведет к полной очистке базы данных приложения. Вы действительно хотите продолжить?");

            if (confirmed)
            {
                try 
                {
                    // DeleteAllItems now propagates SqliteException on corruption
                    await DatesRepositorio.DeleteAllItems();
                    await _uiService.ShowToastAsync("База данных очищена.");
                }
                catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException 
                                        || ex is Microsoft.EntityFrameworkCore.DbUpdateException
                                        || ex.InnerException is Microsoft.Data.Sqlite.SqliteException)
                {
                    // Corruption detected — offer hard reset (physical file delete)
                    var hardConfirmed = await _uiService.ShowConfirmationDialogAsync(
                        "Критическая ошибка БД",
                        "База данных повреждена (malformed). Обычная очистка невозможна. Выполнить ПОЛНЫЙ сброс файла базы данных?");
                        
                    if (hardConfirmed)
                    {
                        var success = DatesRepositorio.HardResetDatabase();
                        await _uiService.ShowToastAsync(success 
                            ? "База данных удалена. Перезапустите приложение." 
                            : "Ошибка удаления файла.");
                        await RefreshData();
                    }
                }
            }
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

        public async Task<bool> CheckPermissionsAsync()
        {
            var smsPermission = await _permissionService.CheckSmsPermissionAsync();
            var storageReadPermission = await _permissionService.CheckStorageReadPermissionAsync();
            var storageWritePermission = await _permissionService.CheckStorageWritePermissionAsync();

            if (smsPermission != PermissionStatus.Granted)
            {
                await _permissionService.RequestSmsPermissionAsync();
            }

            if (storageReadPermission != PermissionStatus.Granted)
            {
                await _permissionService.RequestStorageReadPermissionAsync();
            }

            if (storageWritePermission != PermissionStatus.Granted)
            {
                await _permissionService.RequestStorageWritePermissionAsync();
            }

            return smsPermission == PermissionStatus.Granted &&
                   storageReadPermission == PermissionStatus.Granted &&
                   storageWritePermission == PermissionStatus.Granted;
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

        private List<FinanceItem> _currentFilteredList = new();

        public async ValueTask<ItemsProviderResult<FinanceItem>> GetFinanceItemsProvider(ItemsProviderRequest request, OperacionTyps filterType)
        {
            // Если тип фильтра изменился, или кэш пуст (первый запуск), или запрос сдвигается за пределы (хотя лист в памяти полный)
            // на самом деле MainLayout/Counter вызывает GetActiveItems() при смене таба или фильтра, 
            // так что _currentFilteredList должен быть уже актуальным.
            
            // Но для надежности, если вдруг ItemsProvider вызвался раньше или без обновления:
            if (_currentFilteredList == null || CurentType != filterType)
            {
                 // Это вызовет пересчет статистики, если таб сменился "неявно" (что вряд ли)
                 _currentFilteredList = GetFilteredItems(filterType).ToList();
            }

            var totalCount = _currentFilteredList.Count;
            var pagedItems = _currentFilteredList.Skip(request.StartIndex).Take(request.Count).ToList();

            return new ItemsProviderResult<FinanceItem>(pagedItems, totalCount);
        }

        /// <summary>
        /// Освобождает ресурсы и отписывается от событий, чтобы предотвратить утечки памяти.
        /// </summary>
        public void Dispose()
        {
            _smsReader.SmsReceived -= _smsReader_SmsReceived;
            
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


