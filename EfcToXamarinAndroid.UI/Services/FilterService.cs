using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using MudBlazor;
using System.Globalization;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Управляет фильтрами транзакций и глобальным поисковым запросом.
/// </summary>
public class FilterService : IFilterService
{
    private DateRange? _activeDateRange;
    private decimal? _activeMinAmount;
    private decimal? _activeMaxAmount;
    private string? _activeMcc;
    private string? _activeDescription;
    private string? _activeMccDescription;
    private string? _activeTag;
    private string? _activeGlobalSearch;
    private bool _activeShowDuplicates;

    public bool IsAdvancedFilterActive { get; private set; }

    #region Состояние фильтров (геттеры)

    public DateRange? ActiveDateRange => _activeDateRange;
    public decimal? ActiveMinAmount => _activeMinAmount;
    public decimal? ActiveMaxAmount => _activeMaxAmount;
    public string? ActiveDescription => _activeDescription;
    public string? ActiveMccDescription => _activeMccDescription;
    public string? ActiveTag => _activeTag;
    public string? ActiveGlobalSearch => _activeGlobalSearch;
    public bool ActiveShowDuplicates => _activeShowDuplicates;

    #endregion

    #region Методы установки фильтров

    public void SetDateRange(DateRange? range)
    {
        _activeDateRange = range;
    }

    public void SetMinAmount(decimal? min)
    {
        _activeMinAmount = min;
    }

    public void SetMaxAmount(decimal? max)
    {
        _activeMaxAmount = max;
    }

    public void SetMcc(string? mcc)
    {
        _activeMcc = mcc;
    }

    public void SetAdvancedFilters(
        DateRange? range,
        decimal? minAmount,
        decimal? maxAmount,
        string? description,
        string? mccDescription,
        string? tag,
        string? mcc = null,
        bool showDuplicates = false,
        string? globalSearch = null)
    {
        _activeDateRange = range;
        _activeMinAmount = minAmount;
        _activeMaxAmount = maxAmount;
        _activeMcc = mcc;
        _activeDescription = description;
        _activeMccDescription = mccDescription;
        _activeTag = tag;
        _activeGlobalSearch = string.IsNullOrWhiteSpace(globalSearch) ? null : globalSearch.Trim();
        _activeShowDuplicates = showDuplicates;
        UpdateIsAdvancedFilterActive();

        if (_activeShowDuplicates)
        {
            DatesRepositorio.SearchDuplicate();
        }

        DataFiltred?.Invoke(this, EventArgs.Empty);
    }

    public void ClearAdvancedFilters(Action applyDefaultPeriodCallback)
    {
        _activeDateRange = null;
        _activeMinAmount = null;
        _activeMaxAmount = null;
        _activeMcc = null;
        _activeDescription = null;
        _activeMccDescription = null;
        _activeTag = null;
        _activeGlobalSearch = null;
        _activeShowDuplicates = false;
        UpdateIsAdvancedFilterActive();

        DatesRepositorio.ClearDuplicateFlags();
        applyDefaultPeriodCallback();
        DataFiltred?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region Применение фильтров

    public IEnumerable<FinanceItem> GetFilteredItems(
        IEnumerable<FinanceItem> allItems,
        OperacionTyps type,
        out int filteredCount,
        out decimal filteredSum)
    {
        IEnumerable<FinanceItem> query = allItems;

        // 1. Фильтр по табу (тип операции)
        if (type != OperacionTyps.None)
        {
            query = query.Where(x => x.OperationType == type);
        }
        else
        {
            query = query.Where(x => x.OperationType != OperacionTyps.UNREACHABLE);
        }

        // 2. Фильтр по дате
        if (_activeDateRange is not null)
        {
            if (_activeDateRange.Start.HasValue)
                query = query.Where(x => x.Date.Date >= _activeDateRange.Start.Value.Date);
            if (_activeDateRange.End.HasValue)
                query = query.Where(x => x.Date.Date <= _activeDateRange.End.Value.Date);
        }

        // 3. Фильтр по сумме
        if (_activeMinAmount.HasValue)
            query = query.Where(x => (decimal)x.Sum >= _activeMinAmount.Value);
        if (_activeMaxAmount.HasValue)
            query = query.Where(x => (decimal)x.Sum <= _activeMaxAmount.Value);

        // 4. Фильтр по описанию
        if (!string.IsNullOrWhiteSpace(_activeDescription))
        {
            query = query.Where(x => x.Description != null &&
                                     x.Description.Contains(_activeDescription, StringComparison.OrdinalIgnoreCase));
        }

        // 5. Фильтр по категории (MccDescription)
        if (!string.IsNullOrWhiteSpace(_activeMccDescription))
        {
            query = query.Where(x => x.MccDescription != null &&
                                     x.MccDescription.Equals(_activeMccDescription, StringComparison.OrdinalIgnoreCase));
        }

        // 6. Фильтр по тегу
        if (!string.IsNullOrWhiteSpace(_activeTag))
        {
            query = query.Where(x => x.Title != null &&
                                     x.Title.Contains(_activeTag, StringComparison.OrdinalIgnoreCase));
        }

        // 7. Глобальный поиск по отображаемым полям операции
        if (!string.IsNullOrWhiteSpace(_activeGlobalSearch))
        {
            var search = _activeGlobalSearch;
            query = query.Where(x =>
                ContainsText(x.Description, search) ||
                ContainsText(x.MccDescription, search) ||
                ContainsText(x.Title, search) ||
                ContainsText(x.SmsAddress, search) ||
                ContainsText(x.UnreachableText, search) ||
                ContainsText(x.UnreachableOperationType, search) ||
                x.MCC.ToString(CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString(CultureInfo.CurrentCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString(CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Date.ToString("d", CultureInfo.CurrentCulture).Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        // 8. Фильтр дубликатов
        if (_activeShowDuplicates)
        {
            query = query.Where(x => x.IsPotentialDuplicate);
        }

        var result = query.ToList();

        // Обновляем счётчики
        filteredCount = result.Count;
        filteredSum = result.Sum(x => x.Sum);

        return result;
    }

    #endregion

    private static bool ContainsText(string? value, string search) =>
        value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

    private void UpdateIsAdvancedFilterActive()
    {
        IsAdvancedFilterActive =
            (_activeDateRange?.Start.HasValue == true || _activeDateRange?.End.HasValue == true) ||
            _activeMinAmount.HasValue ||
            _activeMaxAmount.HasValue ||
            !string.IsNullOrWhiteSpace(_activeMcc) ||
            !string.IsNullOrWhiteSpace(_activeDescription) ||
            !string.IsNullOrWhiteSpace(_activeMccDescription) ||
            !string.IsNullOrWhiteSpace(_activeTag) ||
            !string.IsNullOrWhiteSpace(_activeGlobalSearch) ||
            _activeShowDuplicates;
    }

    public event EventHandler? DataFiltred;
}
