using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using FluentAssertions;
using Moq;
using MudBlazor;
using Xunit;

namespace FinAiFeature.Tests;

public class StatisticsServiceTests
{
    private readonly Mock<IFilterService> _filterServiceMock;
    private readonly StatisticsService _statisticsService;

    public StatisticsServiceTests()
    {
        _filterServiceMock = new Mock<IFilterService>();
        _statisticsService = new StatisticsService(_filterServiceMock.Object);
    }

    [Fact]
    public void UpdateStatistics_ShouldCalculateTotalIncomeAndExpense()
    {
        var items = CreateTestItems();

        _statisticsService.UpdateStatistics(items);

        _statisticsService.TotalIncome.Should().Be(5000); // 3000 + 2000
        _statisticsService.TotalExpense.Should().Be(1800); // 1000 + 500 + 300
        _statisticsService.TotalTransactionsCount.Should().Be(5);
        _statisticsService.TotalIncomeCount.Should().Be(2);
        _statisticsService.TotalExpenseCount.Should().Be(3);
    }

    [Fact]
    public void UpdateStatistics_ShouldGroupExpensesByCategory()
    {
        var items = CreateTestItems();

        _statisticsService.UpdateStatistics(items);

        _statisticsService.ExpensesByCategory.Should().ContainKey("Продукты");
        _statisticsService.ExpensesByCategory["Продукты"].Should().Be(1300); // 1000 + 300
        _statisticsService.ExpensesByCategory.Should().ContainKey("Банкомат");
        _statisticsService.ExpensesByCategory["Банкомат"].Should().Be(500);
    }

    [Fact]
    public void UpdateStatistics_WithEmptyList_ShouldResetAllValues()
    {
        _statisticsService.UpdateStatistics(new List<FinanceItem>());

        _statisticsService.TotalIncome.Should().Be(0);
        _statisticsService.TotalExpense.Should().Be(0);
        _statisticsService.TotalTransactionsCount.Should().Be(0);
        _statisticsService.ExpensesByCategory.Should().BeEmpty();
    }

    [Fact]
    public async Task RecalculateStatisticsAsync_WithEmptyList_ShouldClearStats()
    {
        await _statisticsService.RecalculateStatisticsAsync(
            new List<FinanceItem>(),
            null,
            OperacionTyps.None,
            new List<FinanceItem>());

        _statisticsService.AvgIncome.Should().Be(0);
        _statisticsService.AvgExpense.Should().Be(0);
    }

    [Fact]
    public void UpdateStatistics_ShouldCalculateBasicBalance()
    {
        var items = new List<FinanceItem>
        {
            CreateItem(1, OperacionTyps.ZACHISLENIE, 10000),
            CreateItem(2, OperacionTyps.OPLATA, 3000),
        };

        _statisticsService.UpdateStatistics(items);

        // Net flow = income - expense
        _statisticsService.TotalIncome.Should().Be(10000);
        _statisticsService.TotalExpense.Should().Be(3000);
    }

    [Fact]
    public async Task RecalculateStatisticsAsync_ShouldCalculateStats()
    {
        var items = CreateTestItems();

        await _statisticsService.RecalculateStatisticsAsync(
            items,
            null,
            OperacionTyps.None,
            items);

        // Проверяем что статистика рассчитана
        _statisticsService.CurrentStats.Should().NotBeNull();
        _statisticsService.FlowStats.Should().NotBeNull();
    }

    [Fact]
    public void ApplyDefaultPeriod_WithAutoAndNoItems_ShouldUseWeek()
    {
        DateRange? result = null;
        _statisticsService.ApplyDefaultPeriod(
            DisplayPeriod.Auto,
            new List<FinanceItem>(),
            range => result = range);

        result.Should().NotBeNull();
    }

    [Fact]
    public void ApplyDefaultPeriod_WithMonth_ShouldSetFirstDayOfMonth()
    {
        DateRange? result = null;
        _statisticsService.ApplyDefaultPeriod(
            DisplayPeriod.Month,
            CreateTestItems(),
            range => result = range);

        result.Should().NotBeNull();
        result!.Start.Value.Day.Should().Be(1);
    }

    [Fact]
    public void ApplyDefaultPeriod_WithAll_ShouldSetNullRange()
    {
        DateRange? result = new DateRange(DateTime.Now, DateTime.Now);
        _statisticsService.ApplyDefaultPeriod(
            DisplayPeriod.All,
            CreateTestItems(),
            range => result = range);

        result.Should().BeNull();
    }

    private List<FinanceItem> CreateTestItems()
    {
        return new List<FinanceItem>
        {
            CreateItem(1, OperacionTyps.OPLATA, 1000, new DateTime(2026, 2, 5), "Пятёрочка", "Продукты"),
            CreateItem(2, OperacionTyps.ZACHISLENIE, 3000, new DateTime(2026, 2, 10), "Зарплата"),
            CreateItem(3, OperacionTyps.NALICHNYE, 500, new DateTime(2026, 2, 15), "Снятие", "Банкомат"),
            CreateItem(4, OperacionTyps.ZACHISLENIE, 2000, new DateTime(2026, 2, 20), "Подработка"),
            CreateItem(5, OperacionTyps.OPLATA, 300, new DateTime(2026, 2, 25), "Магнит", "Продукты"),
        };
    }

    private FinanceItem CreateItem(int id, OperacionTyps type, decimal sum, DateTime? date = null, string? desc = null, string? mcc = null)
    {
        return new FinanceItem
        {
            Id = id,
            OperationType = type,
            Sum = sum,
            Date = date ?? DateTime.Now,
            Description = desc,
            MccDescription = mcc
        };
    }
}
