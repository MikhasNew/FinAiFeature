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

    public async Task DeleteTransactionsAsync(
        IEnumerable<int> ids,
        Action updateFilteredCacheCallback,
        Action updateStatisticsCallback,
        Action onDataUpdated)
    {
        var idSet = ids.ToHashSet();

        // 1. Optimistic local update
        AllItems = AllItems.Where(x => !idSet.Contains(x.Id)).ToList();
        updateFilteredCacheCallback();
        updateStatisticsCallback();
        onDataUpdated();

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

    public async Task<int> AutoResolveDuplicatesAsync(
        DuplicateSeverity severity,
        Func<IEnumerable<int>, Task> deleteTransactionsCallback,
        Action onDataUpdated)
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

            bool meetsSeverity = severity switch
            {
                DuplicateSeverity.RedOnly => current.DuplicateScore >= 0.8,
                DuplicateSeverity.RedAndOrange => current.DuplicateScore >= 0.4,
                _ => true
            };

            if (toDeleteIds.Contains(current.Id) || keepingIds.Contains(current.Id) || !meetsSeverity)
                continue;

            var currentGroup = new List<DataItem> { current };

            for (int j = i + 1; j < duplicates.Count; j++)
            {
                var next = duplicates[j];

                if (toDeleteIds.Contains(next.Id) || keepingIds.Contains(next.Id))
                    continue;

                var diffMinutes = Math.Abs((next.Date - current.Date).TotalMinutes);
                if (diffMinutes > 5)
                    break;

                bool isSumMatch = (next.Sum == current.Sum || next.OldSum == current.Sum || next.Sum == current.OldSum);

                if (isSumMatch)
                {
                    currentGroup.Add(next);
                }
            }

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
            await deleteTransactionsCallback(toDeleteIds);
            DatesRepositorio.ClearDuplicateFlags();
            DatesRepositorio.SearchDuplicate();
            await LoadFinanceItemsAsync(() => _statisticsService.UpdateStatistics(AllItems));
        }

        return toDeleteIds.Count;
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
