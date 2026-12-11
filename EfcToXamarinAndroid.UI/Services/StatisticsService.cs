using EfcToXamarinAndroid.Core.Models; // DTO классы (FlowStatisticsDto и др.)
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using MudBlazor;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса расчёта статистики: потоки, динамика, категории, прогнозы.
/// </summary>
public class StatisticsService : IStatisticsService
{
    private readonly IFilterService _filterService;
    private readonly TimeProvider _timeProvider;

    public StatisticsService(IFilterService filterService, TimeProvider? timeProvider = null)
    {
        _filterService = filterService;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    private DateTime Today => _timeProvider.GetLocalNow().DateTime.Date;
    private DateTime Now => _timeProvider.GetLocalNow().DateTime;

    #region Статистические данные

    public FlowStatisticsDto FlowStats { get; private set; } = new();
    public DynamicsStatisticsDto DynamicsStats { get; private set; } = new();
    public DynamicsStatisticsDto CategoryStats { get; private set; } = new();
    public PredictionStatisticsDto PredictionStats { get; private set; } = new();
    public TabStatisticsDto CurrentStats { get; private set; } = new();

    public string DynamicsGroupingTitle { get; private set; } = "ДИНАМИКА";
    public double ChartYAxisMax { get; private set; } = 1000;

    public double AvgIncome { get; private set; }
    public double AvgExpense { get; private set; }
    public double MaxIncome { get; private set; }
    public double MaxExpense { get; private set; }

    public decimal TotalIncome { get; private set; }
    public decimal TotalExpense { get; private set; }
    public Dictionary<string, decimal> ExpensesByCategory { get; private set; } = new();

    public int TotalTransactionsCount { get; private set; }
    public int TotalIncomeCount { get; private set; }
    public int TotalExpenseCount { get; private set; }

    public int FiltredTransactionsCount { get; set; }
    public decimal FiltredTransactionsSumm { get; set; }

    #endregion

    /// <summary>
    /// Вычисляет базовую статистику (доходы, расходы, категории) из полного списка.
    /// </summary>
    public void UpdateStatistics(IEnumerable<FinanceItem> allItems)
    {
        var items = allItems.ToList();

        // Сбрасываем предыдущие значения
        TotalIncome = 0;
        TotalExpense = 0;
        TotalTransactionsCount = 0;
        TotalIncomeCount = 0;
        TotalExpenseCount = 0;
        ExpensesByCategory.Clear();

        // Типы операций, которые считаются расходами
        var expenseTypes = new[] { OperacionTyps.OPLATA, OperacionTyps.NALICHNYE };

        TotalTransactionsCount = items.Count;

        // Рассчитываем общие доходы и расходы
        var incomeItems = items.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).ToList();
        TotalIncome = incomeItems.Sum(i => i.Sum);
        TotalIncomeCount = incomeItems.Count;

        var expenseItems = items.Where(i => expenseTypes.Contains(i.OperationType)).ToList();
        TotalExpense = expenseItems.Sum(i => i.Sum);
        TotalExpenseCount = expenseItems.Count;

        // Группируем расходы по категориям (MccDescription)
        ExpensesByCategory = expenseItems
            .Where(i => !string.IsNullOrEmpty(i.MccDescription))
            .GroupBy(i => i.MccDescription!)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Sum));

        // Прогноз на основе всех данных (для initial load)
        CalculatePredictionStatistics(items);
    }

    /// <summary>
    /// Пересчитывает расширенную статистику на основе отфильтрованного списка.
    /// </summary>
    public async Task RecalculateStatisticsAsync(
        IEnumerable<FinanceItem> filteredList,
        DateRange? activeDateRange,
        OperacionTyps curentType,
        IEnumerable<FinanceItem> allItems)
    {
        var capturedList = filteredList.ToList();
        if (capturedList.Count == 0)
        {
            ClearStats();
            return;
        }

        await Task.Run(() =>
        {
            CalculateAdvancedStats(capturedList, activeDateRange, curentType, allItems);
            CalculateFlowStatistics(capturedList);
            CalculateDynamicsStatistics(capturedList);
            CalculateCategoryStatistics(capturedList);
            CalculatePredictionStatistics(capturedList, allItems.ToList());

            // Pre-calculate view values
            AvgIncome = DynamicsStats.DailyIncomeData?.DefaultIfEmpty(0).Average() ?? 0;
            AvgExpense = DynamicsStats.DailyExpenseData?.DefaultIfEmpty(0).Average() ?? 0;
            MaxIncome = DynamicsStats.DailyIncomeData?.DefaultIfEmpty(0).Max() ?? 0;
            MaxExpense = DynamicsStats.DailyExpenseData?.DefaultIfEmpty(0).Max() ?? 0;
        });
    }

    private void ClearStats()
    {
        // W2-18: an empty filter result must zero EVERY DTO — no stale
        // numbers from the previous period may survive.
        AvgIncome = 0;
        AvgExpense = 0;
        MaxIncome = 0;
        MaxExpense = 0;
        TotalIncome = 0;
        TotalExpense = 0;
        TotalTransactionsCount = 0;
        TotalIncomeCount = 0;
        TotalExpenseCount = 0;
        ExpensesByCategory.Clear();
        CurrentStats = new TabStatisticsDto();
        FlowStats = new FlowStatisticsDto();
        DynamicsStats = new DynamicsStatisticsDto();
        CategoryStats = new DynamicsStatisticsDto();
        PredictionStats = new PredictionStatisticsDto();
        ChartYAxisMax = 1000;
    }

    /// <summary>
    /// Расчёт расширенной статистики (средний чек, аномалии, топ категории, сравнение периодов).
    /// </summary>
    private void CalculateAdvancedStats(
        List<FinanceItem> items,
        DateRange? activeDateRange,
        OperacionTyps curentType,
        IEnumerable<FinanceItem> allItems)
    {
        var stats = new TabStatisticsDto();

        if (items.Count > 0)
        {
            // 1. Среднее, Мин, Макс
            stats.AverageCheck = items.Average(x => x.Sum);
            stats.MaxSum = items.Max(x => x.Sum);
            stats.MinSum = items.Min(x => x.Sum);

            // 2. Аномалии (Выбросы)
            decimal threshold = stats.AverageCheck * 2.5m;
            stats.Anomalies = items
                .Where(x => x.Sum > threshold)
                .OrderByDescending(x => x.Sum)
                .Take(5)
                .ToList();

            // 3. Топ 5 MCC и проценты — denominator is the SAME-SIGN total (W2-18)
            var expenseTotal = items.Where(x => x.OperationType != OperacionTyps.ZACHISLENIE && x.OperationType != OperacionTyps.UNREACHABLE).Sum(x => x.Sum);
            var incomeTotal = items.Where(x => x.OperationType == OperacionTyps.ZACHISLENIE).Sum(x => x.Sum);
            if (expenseTotal == 0) expenseTotal = 1;
            if (incomeTotal == 0) incomeTotal = 1;

            stats.TopCategories = items
                .Where(x => !string.IsNullOrEmpty(x.MccDescription))
                .GroupBy(x => (Name: x.MccDescription!, IsExpense: x.OperationType != OperacionTyps.ZACHISLENIE))
                .Select(g => new CategoryStat
                {
                    Name = g.Key.Name,
                    Amount = g.Sum(x => x.Sum),
                    Percentage = (double)((g.Sum(x => x.Sum) / (g.Key.IsExpense ? expenseTotal : incomeTotal)) * 100),
                    IsExpense = g.Key.IsExpense
                })
                .OrderByDescending(x => x.Amount)
                .Take(5)
                .ToList();

            // 4. График
            var dailyGroups = items
                .GroupBy(x => x.Date.Date)
                .OrderBy(g => g.Key)
                .TakeLast(10)
                .ToList();

            stats.DailyChartLabels = dailyGroups.Select(g => g.Key.ToString("dd.MM")).ToArray();
            stats.DailyChartData = dailyGroups.Select(g => (double)g.Count()).ToArray();

            // 5. Сравнение периодов
            DateTime start = activeDateRange?.Start?.Date ?? (allItems.Any() ? allItems.Min(x => x.Date).Date : Today.AddDays(-30));
            DateTime end = activeDateRange?.End?.Date ?? (allItems.Any() ? allItems.Max(x => x.Date).Date : Today);

            var duration = end - start;
            if (duration.TotalDays < 1) duration = TimeSpan.FromDays(30);

            DateTime prevStart = start.Add(-duration);
            DateTime prevEnd = start;

            // W2-18: previous period uses the SAME predicate as the current
            // one (amount/global-search/etc. included), only the window shifts.
            IEnumerable<FinanceItem> baseQuery;
            try
            {
                baseQuery = _filterService.ApplyFilters(allItems, curentType, ignoreDateRange: true)
                            ?? allItems;
            }
            catch
            {
                baseQuery = allItems;
            }

            var prevItems = baseQuery.Where(x => x.Date >= prevStart && x.Date < prevEnd).ToList();

            stats.TotalIncome = (decimal)items.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(i => i.Sum);
            stats.TotalExpense = (decimal)items.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(i => i.Sum);

            stats.LastMonthTotalIncome = (decimal)prevItems.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(i => i.Sum);
            stats.LastMonthTotalExpense = (decimal)prevItems.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(i => i.Sum);
        }

        CurrentStats = stats;
    }

    /// <summary>
    /// Расчёт прогноза: следующий доход, дневной бюджет.
    /// </summary>
    private static DateTime SafeDate(int year, int month, int day)
        => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    private void CalculatePredictionStatistics(List<FinanceItem> currentItems, List<FinanceItem>? balanceSource = null)
    {
        var stats = new PredictionStatisticsDto();

        if (currentItems == null || currentItems.Count == 0)
        {
            PredictionStats = stats;
            return;
        }

        // 1. Current Balance — from the UNFILTERED set when available (W2-18),
        // labelled with the balance item's date. Zero balance from an item is
        // honoured only when it is the latest balance-bearing record.
        var balancePool = balanceSource != null && balanceSource.Count > 0 ? balanceSource : currentItems;
        var latestItemWithBalance = balancePool
            .OrderByDescending(x => x.Date)
            .FirstOrDefault(x => x.Balance > 0);

        if (latestItemWithBalance != null)
        {
            stats.CurrentBalance = latestItemWithBalance.Balance;
            stats.BalanceAsOf = latestItemWithBalance.Date;
        }
        else
        {
            var totalInc = balancePool.Where(x => x.OperationType == OperacionTyps.ZACHISLENIE).Sum(x => x.Sum);
            var totalExp = balancePool.Where(x => x.OperationType != OperacionTyps.ZACHISLENIE && x.OperationType != OperacionTyps.UNREACHABLE).Sum(x => x.Sum);
            stats.CurrentBalance = totalInc - totalExp;
        }

        // 2. Predict Next Income
        var threeMonthsAgo = Today.AddDays(-90);
        var incomeItems = currentItems
            .Where(x => x.OperationType == OperacionTyps.ZACHISLENIE && x.Date >= threeMonthsAgo)
            .ToList();

        if (incomeItems.Any())
        {
            var maxInc = incomeItems.Max(x => x.Sum);
            var significantIncomes = incomeItems.Where(x => x.Sum > maxInc * 0.2m).ToList();

            if (significantIncomes.Any())
            {
                var frequentDays = significantIncomes
                    .GroupBy(x => x.Date.Day)
                    .Select(g => new { Day = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count)
                    .Take(2)
                    .Select(x => x.Day)
                    .OrderBy(x => x)
                    .ToList();

                if (frequentDays.Any())
                {
                    var today = Today;
                    DateTime? nextDate = null;

                    // W2-18: clamp the payday to the month length in BOTH
                    // branches (Feb 31 → Feb 28/29), never skip the month.
                    foreach (var day in frequentDays)
                    {
                        var candidate = SafeDate(today.Year, today.Month, day);
                        if (candidate > today)
                        {
                            nextDate = candidate;
                            break;
                        }
                    }

                    if (nextDate == null)
                    {
                        foreach (var day in frequentDays)
                        {
                            var firstOfNext = new DateTime(today.Year, today.Month, 1).AddMonths(1);
                            nextDate = SafeDate(firstOfNext.Year, firstOfNext.Month, day);
                            break;
                        }
                    }

                    stats.PredictedIncomeDate = nextDate;
                }
            }
        }

        if (stats.PredictedIncomeDate == null)
        {
            var today = Today;
            stats.PredictedIncomeDate = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        }

        var daysUntil = (stats.PredictedIncomeDate.Value - Today).TotalDays;
        if (daysUntil < 1) daysUntil = 1;

        stats.DaysUntilIncome = (int)daysUntil;

        if (stats.CurrentBalance > 0)
        {
            stats.RecommendedDailyBudget = stats.CurrentBalance / (decimal)daysUntil;
        }
        else
        {
            stats.RecommendedDailyBudget = 0;
        }

        PredictionStats = stats;
    }

    /// <summary>
    /// Расчёт потока доходов/расходов и дневного лимита.
    /// </summary>
    private void CalculateFlowStatistics(List<FinanceItem> currentItems)
    {
        var flowStats = new FlowStatisticsDto();

        if (currentItems == null || currentItems.Count == 0)
        {
            flowStats.CurrentPeriodDisplay = Now.ToString("MMMM yyyy");
            FlowStats = flowStats;
            return;
        }

        flowStats.TotalIncome = currentItems.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(x => x.Sum);
        flowStats.TotalExpense = currentItems.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE)
                                             .Where(i => i.OperationType != OperacionTyps.UNREACHABLE)
                                             .Sum(x => x.Sum);

        DateTime startDisplay = _filterService.ActiveDateRange?.Start?.Date ?? currentItems.Min(x => x.Date).Date;
        DateTime endDisplay = _filterService.ActiveDateRange?.End?.Date ?? currentItems.Max(x => x.Date).Date;

        if (_filterService.ActiveDateRange != null && startDisplay.Date != endDisplay.Date)
        {
            flowStats.CurrentPeriodDisplay = $"{startDisplay:dd MMM} - {endDisplay:dd MMM yyyy}";
        }
        else
        {
            flowStats.CurrentPeriodDisplay = $"{startDisplay:dd MMMM yyyy}";
        }

        var today = Today;
        flowStats.IsPeriodInPast = endDisplay < today;

        if (flowStats.IsPeriodInPast)
        {
            flowStats.CalculatedDailyLimit = 0;
        }
        else
        {
            DateTime calculationEndDay = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));

            if (endDisplay < calculationEndDay)
            {
                calculationEndDay = endDisplay;
            }

            var remainingDays = (calculationEndDay - today).TotalDays + 1;
            if (remainingDays < 1) remainingDays = 1;

            var balance = flowStats.NetFlow;
            flowStats.CalculatedDailyLimit = balance > 0 ? balance / (decimal)remainingDays : 0;
        }

        FlowStats = flowStats;
    }

    /// <summary>
    /// Расчёт динамики с авто-группировкой (дни/недели/месяцы/годы).
    /// </summary>
    private void CalculateDynamicsStatistics(List<FinanceItem> currentItems)
    {
        var dynamicsStats = new DynamicsStatisticsDto();

        if (currentItems.Any())
        {
            DateTime minDate = _filterService.ActiveDateRange?.Start?.Date ?? currentItems.Min(x => x.Date).Date;
            DateTime maxDate = _filterService.ActiveDateRange?.End?.Date ?? currentItems.Max(x => x.Date).Date;

            DateTime today = Today;
            if (maxDate > today) maxDate = today;

            var totalDays = (maxDate - minDate).TotalDays;

            var labels = new List<string>();
            var incomeData = new List<double>();
            var expenseData = new List<double>();

            if (totalDays > 730)
            {
                DynamicsGroupingTitle = "ПО ГОДАМ";
                var current = new DateTime(minDate.Year, 1, 1);
                var end = new DateTime(maxDate.Year, 1, 1);

                while (current <= end)
                {
                    labels.Add(current.ToString("yyyy"));
                    var nextYear = current.AddYears(1);
                    var chunk = currentItems.Where(x => x.Date >= current && x.Date < nextYear).ToList();
                    incomeData.Add((double)chunk.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(i => i.Sum));
                    expenseData.Add((double)chunk.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(i => i.Sum));
                    current = current.AddYears(1);
                }
            }
            else if (totalDays > 60)
            {
                DynamicsGroupingTitle = "ПО МЕСЯЦАМ";
                var current = new DateTime(minDate.Year, minDate.Month, 1);
                var end = new DateTime(maxDate.Year, maxDate.Month, 1);

                while (current <= end)
                {
                    labels.Add(current.ToString("MMM yy"));
                    var nextMonth = current.AddMonths(1);
                    var chunk = currentItems.Where(x => x.Date >= current && x.Date < nextMonth).ToList();
                    incomeData.Add((double)chunk.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(i => i.Sum));
                    expenseData.Add((double)chunk.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(i => i.Sum));
                    current = current.AddMonths(1);
                }
            }
            else if (totalDays > 21)
            {
                DynamicsGroupingTitle = "ПО НЕДЕЛЯМ";
                var current = minDate;
                while (current <= maxDate)
                {
                    var weekEnd = current.AddDays(6);
                    if (weekEnd > maxDate) weekEnd = maxDate;
                    labels.Add($"{current:dd.MM}");
                    var chunk = currentItems.Where(x => x.Date.Date >= current && x.Date.Date <= weekEnd).ToList();
                    incomeData.Add((double)chunk.Where(i => i.OperationType == OperacionTyps.ZACHISLENIE).Sum(i => i.Sum));
                    expenseData.Add((double)chunk.Where(i => i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(i => i.Sum));
                    current = current.AddDays(7);
                }
            }
            else
            {
                DynamicsGroupingTitle = "ПО ДНЯМ";
                for (DateTime date = minDate; date <= maxDate; date = date.AddDays(1))
                {
                    labels.Add(date.ToString("dd.MM"));
                    double income = (double)currentItems.Where(i => i.Date.Date == date && i.OperationType == OperacionTyps.ZACHISLENIE).Sum(x => x.Sum);
                    double expense = (double)currentItems.Where(i => i.Date.Date == date && i.OperationType != OperacionTyps.ZACHISLENIE && i.OperationType != OperacionTyps.UNREACHABLE).Sum(x => x.Sum);
                    incomeData.Add(income);
                    expenseData.Add(expense);
                }
            }

            dynamicsStats.DailyChartLabels = labels.ToArray();
            dynamicsStats.DailyIncomeData = incomeData.ToArray();
            dynamicsStats.DailyExpenseData = expenseData.ToArray();

            // Calculate "Nice" Max for Y-Axis
            double maxVal = 0;
            if (expenseData.Any()) maxVal = expenseData.Max();
            if (incomeData.Any()) maxVal = Math.Max(maxVal, incomeData.Max());

            if (maxVal > 0)
            {
                double magnitude = Math.Pow(10, Math.Floor(Math.Log10(maxVal)));
                double normalized = maxVal / magnitude;

                double niceNormalized;
                if (normalized <= 1.0) niceNormalized = 1.0;
                else if (normalized <= 2.0) niceNormalized = 2.0;
                else if (normalized <= 5.0) niceNormalized = 5.0;
                else niceNormalized = 10.0;

                ChartYAxisMax = niceNormalized * magnitude;
            }
            else
            {
                ChartYAxisMax = 1000;
            }
        }

        DynamicsStats = dynamicsStats;
    }

    /// <summary>
    /// Расчёт статистики по категориям.
    /// </summary>
    private void CalculateCategoryStatistics(List<FinanceItem> currentItems)
    {
        var categoryStats = new DynamicsStatisticsDto();

        if (currentItems.Any())
        {
            // W2-18: group by (category, sign); percentage denominator is the
            // same-sign total (expenses % of expenses, income % of income).
            var expenseTotal = currentItems.Where(x => x.OperationType != OperacionTyps.ZACHISLENIE && x.OperationType != OperacionTyps.UNREACHABLE).Sum(x => x.Sum);
            var incomeTotal = currentItems.Where(x => x.OperationType == OperacionTyps.ZACHISLENIE).Sum(x => x.Sum);
            if (expenseTotal == 0) expenseTotal = 1;
            if (incomeTotal == 0) incomeTotal = 1;

            categoryStats.TopCategories = currentItems
                .Where(x => !string.IsNullOrEmpty(x.Description))
                .GroupBy(x => (Name: x.Description!, IsExpense: x.OperationType != OperacionTyps.ZACHISLENIE))
                .Select(g => new CategoryStat
                {
                    Name = g.Key.Name,
                    Amount = g.Sum(x => x.Sum),
                    Percentage = (double)((g.Sum(x => x.Sum) / (g.Key.IsExpense ? expenseTotal : incomeTotal)) * 100),
                    IsExpense = g.Key.IsExpense
                })
                .OrderByDescending(x => x.Amount)
                .Take(5)
                .ToList();
        }

        CategoryStats = categoryStats;
    }

    /// <summary>
    /// Применяет период отображения по умолчанию из конфигурации.
    /// </summary>
    public void ApplyDefaultPeriod(
        DisplayPeriod defaultPeriod,
        IEnumerable<FinanceItem> allItems,
        Action<DateRange?> setDateRangeCallback)
    {
        var period = defaultPeriod;
        DateTime end = Today;
        DateTime start = end;

        if (period == DisplayPeriod.Auto)
        {
            var itemsList = allItems.ToList();
            if (!itemsList.Any())
            {
                period = DisplayPeriod.Week;
            }
            else
            {
                var firstDate = itemsList.Min(x => x.Date).Date;
                var totalDays = (end - firstDate).TotalDays;

                if (totalDays < 60)
                {
                    period = DisplayPeriod.Week;
                }
                else if (totalDays < 180)
                {
                    period = DisplayPeriod.Month;
                }
                else if (totalDays < 365)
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
                start = end.AddDays(-6);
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
                setDateRangeCallback(null);
                return;
            case DisplayPeriod.Auto:
                start = end.AddDays(-6);
                break;
        }

        setDateRangeCallback(new DateRange(start, end));
    }
}
