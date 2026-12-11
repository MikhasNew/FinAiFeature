using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Components.Models;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using MudBlazor;
using Xunit;

namespace FinAiFeature.Tests;

public sealed class FakeTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;
    public FakeTimeProvider(DateTimeOffset now) => _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public override long GetTimestamp() => _now.Ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
}

public class StatisticsFiltersWave2Tests
{
    private static FinanceItem Item(int id, OperacionTyps type, decimal sum, DateTime date,
        string? desc = null, string? mccDesc = null, int mcc = 0, string? title = null, decimal balance = 0)
        => new()
        {
            Id = id, OperationType = type, Sum = sum, Date = date,
            Description = desc, MccDescription = mccDesc, MCC = mcc, Title = title, Balance = balance
        };

    private static StatisticsService StatsAt(DateTimeOffset now, IFilterServiceFactory? factory = null)
        => new(new FilterService(), new FakeTimeProvider(now));

    private interface IFilterServiceFactory { }

    // ---- W2-18 ----

    [Fact]
    public async Task ClearStats_EmptyResult_ResetsAllDtos()
    {
        var now = new DateTimeOffset(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);
        var svc = StatsAt(now);
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.ZACHISLENIE, 5000, new DateTime(2026, 2, 10), "Salary"),
            Item(2, OperacionTyps.OPLATA, 1000, new DateTime(2026, 2, 11), "Shop", "Продукты")
        };
        await svc.RecalculateStatisticsAsync(items, null, OperacionTyps.None, items);
        svc.CurrentStats.TotalIncome.Should().BeGreaterThan(0);

        await svc.RecalculateStatisticsAsync(new List<FinanceItem>(), null, OperacionTyps.None, items);

        svc.CurrentStats.TotalIncome.Should().Be(0);
        svc.CurrentStats.TotalExpense.Should().Be(0);
        svc.FlowStats.TotalIncome.Should().Be(0);
        svc.FlowStats.TotalExpense.Should().Be(0);
        svc.PredictionStats.CurrentBalance.Should().Be(0);
        svc.DynamicsStats.DailyChartLabels.Should().BeEmpty();
        svc.CategoryStats.TopCategories.Should().BeEmpty();
        svc.AvgIncome.Should().Be(0);
    }

    [Fact]
    public async Task PrevPeriod_UsesSamePredicateIncludingAmountFilter()
    {
        var now = new DateTimeOffset(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);
        var filter = new FilterService();
        var range = new DateRange(new DateTime(2026, 2, 1), new DateTime(2026, 2, 28));
        filter.SetAdvancedFilters(range, 100, null, null, null, null);
        var svc = new StatisticsService(filter, new FakeTimeProvider(now));

        var all = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 50, new DateTime(2026, 1, 10), "PrevSmall"),   // below min -> excluded from BOTH periods
            Item(2, OperacionTyps.OPLATA, 200, new DateTime(2026, 1, 20), "PrevBig"),    // prev period, >= min
            Item(3, OperacionTyps.OPLATA, 150, new DateTime(2026, 2, 10), "CurBig"),
        };
        var filtered = filter.GetFilteredItems(all, OperacionTyps.None, out _, out _).ToList();

        await svc.RecalculateStatisticsAsync(filtered, range, OperacionTyps.None, all);

        svc.CurrentStats.LastMonthTotalExpense.Should().Be(200m, "prev period must apply the same amount predicate");
        svc.CurrentStats.TotalExpense.Should().Be(150m);
    }

    [Fact]
    public async Task CategoryPercent_UsesSameSignDenominator()
    {
        var now = new DateTimeOffset(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);
        var svc = StatsAt(now);
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.ZACHISLENIE, 10000, new DateTime(2026, 2, 1), "Salary", "Зарплата"),
            Item(2, OperacionTyps.OPLATA, 1000, new DateTime(2026, 2, 5), "Shop", "Продукты"),
        };
        await svc.RecalculateStatisticsAsync(items, null, OperacionTyps.None, items);

        var groceries = svc.CurrentStats.TopCategories.Single(c => c.Name == "Продукты");
        groceries.Percentage.Should().BeApproximately(100.0, 0.001, "groceries are 100% of EXPENSES, salary must not dilute");
    }

    [Fact]
    public async Task Prediction_Day31Payday_ClampsToFeb28()
    {
        var now = new DateTimeOffset(2026, 2, 10, 12, 0, 0, TimeSpan.Zero);
        var svc = StatsAt(now);
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.ZACHISLENIE, 3000, new DateTime(2025, 12, 31, 10, 0, 0), "Salary"),
            Item(2, OperacionTyps.ZACHISLENIE, 3000, new DateTime(2026, 1, 31, 10, 0, 0), "Salary"),
            Item(3, OperacionTyps.OPLATA, 500, new DateTime(2026, 2, 5), "Shop"),
        };
        await svc.RecalculateStatisticsAsync(items, null, OperacionTyps.None, items);

        svc.PredictionStats.PredictedIncomeDate.Should().Be(new DateTime(2026, 2, 28),
            "a 31st payday must clamp to Feb 28 instead of skipping February");
    }

    [Fact]
    public async Task Prediction_BalanceComesFromUnfilteredItems()
    {
        var now = new DateTimeOffset(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);
        var svc = StatsAt(now);
        var filtered = new List<FinanceItem> { Item(2, OperacionTyps.OPLATA, 100, new DateTime(2026, 2, 10), "Shop") };
        var all = new List<FinanceItem>
        {
            Item(1, OperacionTyps.ZACHISLENIE, 5000, new DateTime(2026, 2, 1), "Salary", balance: 7777m),
            Item(2, OperacionTyps.OPLATA, 100, new DateTime(2026, 2, 10), "Shop"),
        };
        await svc.RecalculateStatisticsAsync(filtered, null, OperacionTyps.None, all);

        svc.PredictionStats.CurrentBalance.Should().Be(7777m, "balance source is the unfiltered set");
    }

    [Fact]
    public async Task Dynamics_MonthBucketsIncludeFractionalSecondsAtBoundary()
    {
        var now = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);
        var svc = StatsAt(now);
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 10, new DateTime(2026, 1, 31, 23, 59, 59, 500), "A"),
            Item(2, OperacionTyps.OPLATA, 20, new DateTime(2026, 2, 1, 0, 0, 0, 500), "B"),
            Item(3, OperacionTyps.OPLATA, 30, new DateTime(2026, 3, 10, 12, 0, 0), "C"),
        };
        await svc.RecalculateStatisticsAsync(items, null, OperacionTyps.None, items);

        svc.DynamicsStats.DailyExpenseData.Should().NotBeEmpty();
        svc.DynamicsStats.DailyExpenseData.Sum().Should().BeApproximately(60.0, 0.001,
            "boundary fractional-second items must land in a bucket, not fall between them");
    }

    // ---- W2-19 filters ----

    [Fact]
    public void MccFilter_AppliesCodeFilter()
    {
        var filter = new FilterService();
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 100, DateTime.Now, "A", mcc: 5411),
            Item(2, OperacionTyps.OPLATA, 200, DateTime.Now, "B", mcc: 5812),
        };
        filter.SetAdvancedFilters(null, null, null, null, null, null, mcc: "5411");
        var result = filter.GetFilteredItems(items, OperacionTyps.None, out _, out _).ToList();
        result.Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Fact]
    public void CategoryFilter_ContainsTrimmedPartial()
    {
        var filter = new FilterService();
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 100, DateTime.Now, "A", "Продукты"),
            Item(2, OperacionTyps.OPLATA, 200, DateTime.Now, "B", "Транспорт"),
        };
        filter.SetAdvancedFilters(null, null, null, null, "  прод ", null);
        var result = filter.GetFilteredItems(items, OperacionTyps.None, out _, out _).ToList();
        result.Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Fact]
    public void TagFilter_TokenEquality_NotSubstring()
    {
        var filter = new FilterService();
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 100, DateTime.Now, title: "победа"),
            Item(2, OperacionTyps.OPLATA, 200, DateTime.Now, title: "еда обед"),
        };
        filter.SetAdvancedFilters(null, null, null, null, null, "еда");
        var result = filter.GetFilteredItems(items, OperacionTyps.None, out _, out _).ToList();
        result.Should().ContainSingle().Which.Id.Should().Be(2);
    }

    [Fact]
    public void GlobalSearch_FindsF2AmountAndIsoDate()
    {
        var filter = new FilterService();
        var items = new List<FinanceItem>
        {
            Item(1, OperacionTyps.OPLATA, 1500m, new DateTime(2026, 2, 5, 12, 0, 0), "ShopA"),
            Item(2, OperacionTyps.OPLATA, 10m, new DateTime(2026, 3, 1, 12, 0, 0), "ShopB"),
        };
        filter.SetAdvancedFilters(null, null, null, null, null, null, globalSearch: "1500.00");
        filter.GetFilteredItems(items, OperacionTyps.None, out _, out _).Should().ContainSingle();

        filter.SetAdvancedFilters(null, null, null, null, null, null, globalSearch: "2026-02-05");
        filter.GetFilteredItems(items, OperacionTyps.None, out _, out _).Should().ContainSingle();
    }

    // ---- W2-20 resolver (pure) ----

    private static DataItem Tx(int id, string merchant, decimal sum, DateTime date, int karta = 1234,
        OperacionTyps type = OperacionTyps.OPLATA, double score = 0.9, bool isParent = false)
    {
        var item = new DataItem(type, date)
        {
            Id = id, Sum = sum, Karta = karta, Descripton = merchant,
            IsPotentialDuplicate = true, DuplicateScore = score
        };
        if (isParent) item.IsParent = true; // user-edited marker
        return item;
    }

    [Fact]
    public void Resolver_DistinctMerchants_NotGrouped()
    {
        var d = new DateTime(2026, 1, 15, 10, 0, 0);
        var items = new List<DataItem> { Tx(1, "ShopA", 100, d), Tx(2, "ShopB", 100, d.AddMinutes(1)) };
        DuplicateResolver.FindGroups(items, DuplicateSeverity.All).Should().BeEmpty();
    }

    [Fact]
    public void Resolver_DistinctCards_NotGrouped()
    {
        var d = new DateTime(2026, 1, 15, 10, 0, 0);
        var items = new List<DataItem> { Tx(1, "Shop", 100, d, karta: 1111), Tx(2, "Shop", 100, d.AddMinutes(1), karta: 2222) };
        DuplicateResolver.FindGroups(items, DuplicateSeverity.All).Should().BeEmpty();
    }

    [Fact]
    public void Resolver_TrueDuplicates_Grouped_KeeperPrefersUserEdited()
    {
        var d = new DateTime(2026, 1, 15, 10, 0, 0);
        var edited = Tx(2, " shop ", 100, d.AddMinutes(1), isParent: true);
        var items = new List<DataItem> { Tx(1, "Shop", 100, d), edited };
        var groups = DuplicateResolver.FindGroups(items, DuplicateSeverity.All);
        groups.Should().ContainSingle();
        groups[0].KeeperId.Should().Be(2, "user-edited item is preferred as keeper");
        groups[0].DeleteIds.Should().Equal(1);
    }

    [Fact]
    public void Resolver_SeverityPerPair_RedOnlyRequiresHighScore()
    {
        var d = new DateTime(2026, 1, 15, 10, 0, 0);
        var items = new List<DataItem> { Tx(1, "Shop", 100, d, score: 0.9), Tx(2, "Shop", 100, d.AddMinutes(1), score: 0.5) };
        DuplicateResolver.FindGroups(items, DuplicateSeverity.RedOnly).Should().BeEmpty();
        DuplicateResolver.FindGroups(items, DuplicateSeverity.All).Should().ContainSingle();
    }

    // ---- W2-20 DB failure reporting (integration) ----

    [Fact]
    public async Task DeleteTransactions_DbFailure_RollsBackAndReportsZero()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"finai-del-{Guid.NewGuid():N}.db");
        DatesRepositorio.DbPathOverride = dbPath;
        DatesRepositorio.ClearStaticDataForTests();
        try
        {
            await DatesRepositorio.SetDatasFromDB();
            var item = new DataItem(OperacionTyps.OPLATA, new DateTime(2026, 1, 15, 10, 0, 0)) { Sum = 10m, Descripton = "DELME" };
            await DatesRepositorio.AddDatas(new List<DataItem> { item });
            var seeded = DatesRepositorio.DataItems.Single(x => x.Descripton == "DELME");

            var statsSvc = new StatisticsService(new FilterService());
            var dm = new DataManagementService(statsSvc);
            var finance = new FinanceItem { Id = seeded.Id, Sum = 10m, Date = seeded.Date, Description = "DELME", OperationType = OperacionTyps.OPLATA };
            dm.AllItems = new List<FinanceItem> { finance };

            await using var lockConn = new SqliteConnection($"Filename={dbPath};Default Timeout=1;Pooling=False");
            await lockConn.OpenAsync();
            using (var cmd = lockConn.CreateCommand()) { cmd.CommandText = "BEGIN EXCLUSIVE; CREATE TABLE IF NOT EXISTS lockprobe(x); INSERT INTO lockprobe VALUES (1);"; await cmd.ExecuteNonQueryAsync(); }

            var deleted = await dm.DeleteTransactionsAsync(new[] { seeded.Id }, () => { }, () => { }, () => { });

            deleted.Should().Be(0, "DB failure must be reported, not a false success count");
            dm.AllItems.Should().ContainSingle("failed delete rolls the UI list back");
        }
        finally
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            try { File.Delete(dbPath); } catch { }
        }
    }
}
