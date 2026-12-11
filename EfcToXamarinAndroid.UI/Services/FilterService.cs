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
    public string? ActiveMcc => _activeMcc;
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
        _activeMcc = string.IsNullOrWhiteSpace(mcc) ? null : mcc.Trim();
    }

    private static string? Trimmed(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
        _activeMcc = Trimmed(mcc);
        _activeDescription = Trimmed(description);
        _activeMccDescription = Trimmed(mccDescription);
        _activeTag = Trimmed(tag);
        _activeGlobalSearch = Trimmed(globalSearch);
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
        var result = ApplyFilters(allItems, type).ToList();
        filteredCount = result.Count;
        filteredSum = result.Sum(x => x.Sum);
        return result;
    }

    public IEnumerable<FinanceItem> ApplyFilters(
        IEnumerable<FinanceItem> allItems,
        OperacionTyps type,
        bool ignoreDateRange = false)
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

        // 2. Фильтр по дате (inclusive at both day boundaries)
        if (!ignoreDateRange && _activeDateRange is not null)
        {
            if (_activeDateRange.Start.HasValue)
                query = query.Where(x => x.Date.Date >= _activeDateRange.Start.Value.Date);
            if (_activeDateRange.End.HasValue)
                query = query.Where(x => x.Date.Date <= _activeDateRange.End.Value.Date);
        }

        // 3. Фильтр по сумме (boundary equality)
        if (_activeMinAmount.HasValue)
            query = query.Where(x => x.Sum >= _activeMinAmount.Value);
        if (_activeMaxAmount.HasValue)
            query = query.Where(x => x.Sum <= _activeMaxAmount.Value);

        // 4. MCC code filter (W2-19: implemented, matches SetMcc state)
        if (!string.IsNullOrWhiteSpace(_activeMcc))
        {
            var mcc = _activeMcc.Trim();
            query = query.Where(x => x.MCC.ToString(CultureInfo.InvariantCulture) == mcc);
        }

        // 5. Фильтр по описанию
        if (!string.IsNullOrWhiteSpace(_activeDescription))
        {
            var desc = _activeDescription.Trim();
            query = query.Where(x => x.Description != null &&
                                     x.Description.Contains(desc, StringComparison.OrdinalIgnoreCase));
        }

        // 6. Категория: case-insensitive CONTAINS (decision §5.6, matches drawer affordance)
        if (!string.IsNullOrWhiteSpace(_activeMccDescription))
        {
            var cat = _activeMccDescription.Trim();
            query = query.Where(x => x.MccDescription != null &&
                                     x.MccDescription.Contains(cat, StringComparison.OrdinalIgnoreCase));
        }

        // 7. Тег: token equality over Title chips (decision §5.6)
        if (!string.IsNullOrWhiteSpace(_activeTag))
        {
            var tag = _activeTag.Trim();
            query = query.Where(x => HasTagToken(x.Title, tag));
        }

        // 8. Глобальный поиск по отображаемым полям (+ F2 amounts, ISO/local dates)
        if (!string.IsNullOrWhiteSpace(_activeGlobalSearch))
        {
            var search = _activeGlobalSearch.Trim();
            query = query.Where(x =>
                ContainsText(x.Description, search) ||
                ContainsText(x.MccDescription, search) ||
                ContainsText(x.Title, search) ||
                ContainsText(x.SmsAddress, search) ||
                ContainsText(x.UnreachableText, search) ||
                ContainsText(x.UnreachableOperationType, search) ||
                x.MCC.ToString(CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString(CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString("F2", CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString(CultureInfo.CurrentCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Sum.ToString("F2", CultureInfo.CurrentCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                x.Date.ToString("d", CultureInfo.CurrentCulture).Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        // 9. Фильтр дубликатов
        if (_activeShowDuplicates)
        {
            query = query.Where(x => x.IsPotentialDuplicate);
        }

        return query.ToList();
    }

    private static bool HasTagToken(string? title, string tag)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        foreach (var token in title.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(token.Trim(), tag, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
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
