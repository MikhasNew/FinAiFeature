using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using MudBlazor;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса управления фильтрами транзакций.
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
    private bool _activeShowDuplicates;

    public bool IsAdvancedFilterActive { get; private set; }

    #region Состояние фильтров (геттеры)

    public DateRange? ActiveDateRange => _activeDateRange;
    public decimal? ActiveMinAmount => _activeMinAmount;
    public decimal? ActiveMaxAmount => _activeMaxAmount;
    public string? ActiveDescription => _activeDescription;
    public string? ActiveMccDescription => _activeMccDescription;
    public string? ActiveTag => _activeTag;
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
        bool showDuplicates = false)
    {
        _activeDateRange = range;
        _activeMinAmount = minAmount;
        _activeMaxAmount = maxAmount;
        _activeMcc = mcc;
        _activeDescription = description;
        _activeMccDescription = mccDescription;
        _activeTag = tag;
        _activeShowDuplicates = showDuplicates;
        IsAdvancedFilterActive = true;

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
        _activeShowDuplicates = false;
        IsAdvancedFilterActive = false;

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
        out float filteredSum)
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

        // 7. Фильтр дубликатов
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

    public event EventHandler? DataFiltred;
}
