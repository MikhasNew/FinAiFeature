using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.UI.Components.Models;
using MudBlazor;

namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис управления фильтрами транзакций (дата, сумма, описание, категория, теги, дубликаты).
/// </summary>
public interface IFilterService
{
    #region Состояние фильтров

    DateRange? ActiveDateRange { get; }
    string? ActiveMcc { get; }
    decimal? ActiveMinAmount { get; }
    decimal? ActiveMaxAmount { get; }
    string? ActiveDescription { get; }
    string? ActiveMccDescription { get; }
    string? ActiveTag { get; }
    string? ActiveGlobalSearch { get; }
    bool ActiveShowDuplicates { get; }
    bool IsAdvancedFilterActive { get; }

    #endregion

    #region Методы установки фильтров

    /// <summary>Устанавливает период фильтрации.</summary>
    void SetDateRange(DateRange? range);

    /// <summary>Устанавливает минимальную сумму фильтра.</summary>
    void SetMinAmount(decimal? min);

    /// <summary>Устанавливает максимальную сумму фильтра.</summary>
    void SetMaxAmount(decimal? max);

    /// <summary>Устанавливает MCC код фильтра.</summary>
    void SetMcc(string? mcc);

    /// <summary>Применяет все фильтры одновременно.</summary>
    void SetAdvancedFilters(
        DateRange? range,
        decimal? minAmount,
        decimal? maxAmount,
        string? description,
        string? mccDescription,
        string? tag,
        string? mcc = null,
        bool showDuplicates = false,
        string? globalSearch = null);

    /// <summary>Сбрасывает все фильтры.</summary>
    void ClearAdvancedFilters(Action applyDefaultPeriodCallback);

    #endregion

    #region Применение фильтров

    /// <summary>
    /// Возвращает отфильтрованные элементы по типу операции.
    /// </summary>
    /// <param name="allItems">Полный список элементов для фильтрации.</param>
    /// <param name="type">Тип операции для фильтрации.</param>
    /// <param name="filteredCount">Выходной параметр: количество отфильтрованных записей.</param>
    /// <param name="filteredSum">Выходной параметр: сумма отфильтрованных записей.</param>
    /// <returns>Отфильтрованный список FinanceItem.</returns>
    IEnumerable<FinanceItem> GetFilteredItems(
        IEnumerable<FinanceItem> allItems,
        OperacionTyps type,
        out int filteredCount,
        out decimal filteredSum);

    /// <summary>
    /// Applies the ACTIVE predicate (all filters except, optionally, the date
    /// range) — used so previous-period statistics share the current predicate (W2-18).
    /// </summary>
    IEnumerable<FinanceItem> ApplyFilters(
        IEnumerable<FinanceItem> allItems,
        OperacionTyps type,
        bool ignoreDateRange = false);

    #endregion

    /// <summary>Срабатывает при применении/сбросе фильтров.</summary>
    event EventHandler? DataFiltred;
}
