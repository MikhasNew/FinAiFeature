using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Components.Models;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса управления данными: загрузка, удаление, дубликаты, кэширование.
/// </summary>
public class DataManagementService : IDataManagementService
{
    private readonly IStatisticsService _statisticsService;
    private List<FinanceItem> _allItems = [];

    public List<FinanceItem> AllItems 
    { 
        get => _allItems; 
        set => _allItems = value; 
    }
    
    public Dictionary<OperacionTyps, List<FinanceItem>> FilteredItems { get; private set; } = new();

    private List<FinanceItem> _currentFilteredList = new();

    public DataManagementService(IStatisticsService statisticsService)
    {
        _statisticsService = statisticsService;
    }

    public async Task LoadFinanceItemsAsync(Action updateStatisticsCallback)
    {
        var data = DatesRepositorio.DataItems ?? [];
        _currentFilteredList = new(); // Invalidate cache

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
                UnreachableOperationType = item.UnreachableOperacionTyp,
                SmsAddress = item.SmsAdress,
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
        _statisticsService.UpdateStatistics(AllItems);
        DataUpdated?.Invoke(this, EventArgs.Empty);
        await Task.CompletedTask;
    }

    public async Task<int> DeleteTransactionsAsync(
        IEnumerable<int> ids,
        Action updateFilteredCacheCallback,
        Action updateStatisticsCallback,
        Action onDataUpdated)
    {
        var idSet = ids.ToHashSet();
        var removed = AllItems.Where(x => idSet.Contains(x.Id)).ToList();

        // 1. Optimistic local update
        AllItems = AllItems.Where(x => !idSet.Contains(x.Id)).ToList();
        updateFilteredCacheCallback();
        updateStatisticsCallback();
        onDataUpdated();

        // 2. Persist deletes; roll back UI entries whose DB delete failed (W2-20).
        var deleted = 0;
        var failed = new List<FinanceItem>();
        foreach (var id in idSet)
        {
            var dataItem = DatesRepositorio.DataItems.FirstOrDefault(x => x.Id == id);
            if (dataItem == null)
            {
                deleted++;
                continue;
            }

            if (await DatesRepositorio.DeleteItem(dataItem))
                deleted++;
            else
            {
                var ui = removed.FirstOrDefault(x => x.Id == id);
                if (ui != null) failed.Add(ui);
            }
        }

        if (failed.Count > 0)
        {
            AllItems = AllItems.Concat(failed).OrderByDescending(x => x.Date).ToList();
            updateFilteredCacheCallback();
            updateStatisticsCallback();
            onDataUpdated();
        }

        return deleted;
    }

    public List<DuplicateGroup> GetDuplicateGroupsPreview(DuplicateSeverity severity)
        => DuplicateResolver.FindGroups(DatesRepositorio.DataItems, severity);

    public async Task<int> AutoResolveDuplicatesAsync(
        DuplicateSeverity severity,
        Func<IEnumerable<int>, Task> deleteTransactionsCallback,
        Action onDataUpdated)
    {
        // Strict grouping via DuplicateResolver (W2-20); preview is available
        // separately via GetDuplicateGroupsPreview for per-group confirm UI.
        var groups = GetDuplicateGroupsPreview(severity);
        var toDeleteIds = groups.SelectMany(g => g.DeleteIds).ToHashSet();
        if (!toDeleteIds.Any()) return 0;

        await deleteTransactionsCallback(toDeleteIds);

        // Report only what is actually gone from the repository (DB-verified).
        var actuallyDeleted = toDeleteIds.Count(id => DatesRepositorio.DataItems.All(x => x.Id != id));

        DatesRepositorio.ClearDuplicateFlags();
        DatesRepositorio.SearchDuplicate();
        await LoadFinanceItemsAsync(() => _statisticsService.UpdateStatistics(AllItems));
        return actuallyDeleted;
    }

    public void SetCurrentFilteredList(List<FinanceItem> list)
    {
        _currentFilteredList = list;
    }

    public List<FinanceItem> GetCurrentFilteredList()
    {
        return _currentFilteredList ?? [];
    }

    public async ValueTask<ItemsProviderResult<FinanceItem>> GetFinanceItemsProvider(
        ItemsProviderRequest request,
        OperacionTyps filterType,
        Func<OperacionTyps, IEnumerable<FinanceItem>> getFilteredItemsCallback)
    {
        if (_currentFilteredList == null || _currentFilteredList.Count == 0)
        {
            _currentFilteredList = getFilteredItemsCallback(filterType).ToList();
        }

        var totalCount = _currentFilteredList.Count;
        var pagedItems = _currentFilteredList.Skip(request.StartIndex).Take(request.Count).ToList();

        return new ItemsProviderResult<FinanceItem>(pagedItems, totalCount);
    }

    public void UpdateFilteredCache()
    {
        FilteredItems.Clear();
        foreach (OperacionTyps type in Enum.GetValues(typeof(OperacionTyps)))
        {
            FilteredItems[type] = AllItems
                .Where(f => f.OperationType.ToString() == type.ToString())
                .ToList();
        }
    }

    public event EventHandler? DataUpdated;
}
