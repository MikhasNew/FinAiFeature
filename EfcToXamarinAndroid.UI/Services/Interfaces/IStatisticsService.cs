using EfcToXamarinAndroid.Core.Models; // DTO классы
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.UI.Components.Models;
using MudBlazor;

namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис расчёта статистики: потоки, динамика, категории, прогнозы.
/// </summary>
public interface IStatisticsService
{
    #region Статистические данные

    FlowStatisticsDto FlowStats { get; }
    DynamicsStatisticsDto DynamicsStats { get; }
    DynamicsStatisticsDto CategoryStats { get; }
    PredictionStatisticsDto PredictionStats { get; }
    TabStatisticsDto CurrentStats { get; }

    string DynamicsGroupingTitle { get; }
    double ChartYAxisMax { get; }

    double AvgIncome { get; }
    double AvgExpense { get; }
    double MaxIncome { get; }
    double MaxExpense { get; }

    decimal TotalIncome { get; }
    decimal TotalExpense { get; }
    Dictionary<string, decimal> ExpensesByCategory { get; }

    int TotalTransactionsCount { get; }
    int TotalIncomeCount { get; }
    int TotalExpenseCount { get; }

    int FiltredTransactionsCount { get; set; }
    decimal FiltredTransactionsSumm { get; set; }

    #endregion

    /// <summary>
    /// Вычисляет базовую статистику (доходы, расходы, категории) из полного списка.
    /// </summary>
    void UpdateStatistics(IEnumerable<FinanceItem> allItems);

    /// <summary>
    /// Пересчитывает расширенную статистику на основе отфильтрованного списка.
    /// Вызывается асинхронно с debouncing из UI.
    /// </summary>
    Task RecalculateStatisticsAsync(
        IEnumerable<FinanceItem> filteredList,
        DateRange? activeDateRange,
        OperacionTyps curentType,
        IEnumerable<FinanceItem> allItems);

    /// <summary>
    /// Применяет период отображения по умолчанию из конфигурации.
    /// </summary>
    void ApplyDefaultPeriod(
        DisplayPeriod defaultPeriod,
        IEnumerable<FinanceItem> allItems,
        Action<DateRange?> setDateRangeCallback);
}
