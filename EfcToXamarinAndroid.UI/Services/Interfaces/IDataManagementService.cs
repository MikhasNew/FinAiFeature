using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.ViewModels; // DuplicateSeverity
using EfcToXamarinAndroid.UI.Components.Models;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис управления данными: загрузка, удаление, дубликаты, кэширование.
/// </summary>
public interface IDataManagementService
{
    /// <summary>Полный список всех финансовых элементов.</summary>
    List<FinanceItem> AllItems { get; set; }

    /// <summary>Кэш отфильтрованных элементов по типу операции.</summary>
    Dictionary<OperacionTyps, List<FinanceItem>> FilteredItems { get; }

    /// <summary>Загружает FinanceItem из DatesRepositorio и обновляет статистику.</summary>
    Task LoadFinanceItemsAsync(Action updateStatisticsCallback);

    /// <summary>
    /// Удаляет транзакции по ID с оптимистичным обновлением UI.
    /// Returns the number ACTUALLY deleted; DB failures roll the UI list back (W2-20).
    /// </summary>
    Task<int> DeleteTransactionsAsync(
        IEnumerable<int> ids,
        Action updateFilteredCacheCallback,
        Action updateStatisticsCallback,
        Action onDataUpdated);

    /// <summary>Duplicate groups eligible for auto-resolve, for UI preview/confirm (W2-20).</summary>
    List<DuplicateGroup> GetDuplicateGroupsPreview(DuplicateSeverity severity);

    /// <summary>
    /// Автоматически разрешает дубликаты на основе уровня строгости.
    /// </summary>
    /// <returns>Количество удалённых транзакций.</returns>
    Task<int> AutoResolveDuplicatesAsync(
        DuplicateSeverity severity,
        Func<IEnumerable<int>, Task> deleteTransactionsCallback,
        Action onDataUpdated);

    /// <summary>
    /// Возвращает分页结果 для виртуализации Blazor.
    /// </summary>
    void SetCurrentFilteredList(List<FinanceItem> list);
    List<FinanceItem> GetCurrentFilteredList();
    void UpdateFilteredCache();

    ValueTask<ItemsProviderResult<FinanceItem>> GetFinanceItemsProvider(
        ItemsProviderRequest request,
        OperacionTyps filterType,
        Func<OperacionTyps, IEnumerable<FinanceItem>> getFilteredItemsCallback);

    /// <summary>Срабатывает при обновлении данных (загрузка, удаление).</summary>
    event EventHandler? DataUpdated;
}
