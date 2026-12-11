using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using FluentAssertions;
using Moq;
using MudBlazor;
using System.Globalization;
using Xunit;

namespace FinAiFeature.Tests;

public class FilterServiceTests
{
    private readonly FilterService _filterService;

    public FilterServiceTests()
    {
        _filterService = new FilterService();
    }

    [Fact]
    public void SetAdvancedFilters_ShouldSetAllFilterValues()
    {
        var dateRange = new DateRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 31));
        _filterService.SetAdvancedFilters(dateRange, 100, 1000, "test", "Продукты", "тег", "1234", true);

        _filterService.ActiveDateRange.Should().Be(dateRange);
        _filterService.ActiveMinAmount.Should().Be(100);
        _filterService.ActiveMaxAmount.Should().Be(1000);
        _filterService.ActiveDescription.Should().Be("test");
        _filterService.ActiveMccDescription.Should().Be("Продукты");
        _filterService.ActiveTag.Should().Be("тег");
        _filterService.ActiveShowDuplicates.Should().BeTrue();
        _filterService.IsAdvancedFilterActive.Should().BeTrue();
    }

    [Fact]
    public void ClearAdvancedFilters_ShouldResetAllValues()
    {
        _filterService.SetAdvancedFilters(
            new DateRange(DateTime.Now.AddDays(-30), DateTime.Now),
            100, 1000, "test", "Продукты", "тег", null, true);

        bool callbackCalled = false;
        _filterService.ClearAdvancedFilters(() => callbackCalled = true);

        _filterService.ActiveDateRange.Should().BeNull();
        _filterService.ActiveMinAmount.Should().BeNull();
        _filterService.ActiveMaxAmount.Should().BeNull();
        _filterService.ActiveDescription.Should().BeNull();
        _filterService.ActiveMccDescription.Should().BeNull();
        _filterService.ActiveTag.Should().BeNull();
        _filterService.ActiveShowDuplicates.Should().BeFalse();
        _filterService.IsAdvancedFilterActive.Should().BeFalse();
        callbackCalled.Should().BeTrue();
    }

    [Fact]
    public void GetFilteredItems_WithNoFilters_ShouldReturnAllItems()
    {
        var items = CreateTestItems();

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out int count, out decimal sum);

        // Все кроме UNREACHABLE
        result.Should().HaveCount(4);
        count.Should().Be(4);
    }

    [Fact]
    public void GetFilteredItems_WithOperationTypeFilter_ShouldReturnOnlyMatchingType()
    {
        var items = CreateTestItems();

        var result = _filterService.GetFilteredItems(items, OperacionTyps.OPLATA, out int count, out decimal sum);

        result.Should().HaveCount(2); // Пятёрочка + Такси
        count.Should().Be(2);
    }

    [Fact]
    public void GetFilteredItems_WithDateRangeFilter_ShouldFilterByDate()
    {
        var items = CreateTestItems();
        _filterService.SetAdvancedFilters(
            new DateRange(new DateTime(2026, 2, 1), new DateTime(2026, 2, 28)),
            null, null, null, null, null);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().HaveCount(3); // Февраль: Пятёрочка, Зарплата, Такси
    }

    [Fact]
    public void GetFilteredItems_WithAmountRangeFilter_ShouldFilterByAmount()
    {
        var items = CreateTestItems();
        _filterService.SetAdvancedFilters(null, 600, 1800, null, null, null);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().HaveCount(2); // 1500 и 800
    }

    [Fact]
    public void GetFilteredItems_WithDescriptionFilter_ShouldFilterByText()
    {
        var items = CreateTestItems();
        _filterService.SetAdvancedFilters(null, null, null, "Пятёрочка", null, null);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().HaveCount(1);
        result.First().Description.Should().Contain("Пятёрочка");
    }

    [Theory]
    [InlineData("ТАКСИ")]
    [InlineData("транспорт")]
    [InlineData("метка")]
    [InlineData("BELARUSBANK")]
    public void GetFilteredItems_WithGlobalSearch_ShouldMatchAcrossTransactionFields(string search)
    {
        var items = CreateTestItems();
        items[4].Title = "метка";
        items[4].SmsAddress = "Belarusbank";
        _filterService.SetAdvancedFilters(null, null, null, null, null, null, globalSearch: search);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().ContainSingle().Which.Id.Should().Be(5);
    }

    [Fact]
    public void SetAdvancedFilters_ShouldNormalizeGlobalSearchAndClearIt()
    {
        _filterService.SetAdvancedFilters(null, null, null, null, null, null, globalSearch: "  магазин  ");

        _filterService.ActiveGlobalSearch.Should().Be("магазин");
        _filterService.IsAdvancedFilterActive.Should().BeTrue();

        _filterService.ClearAdvancedFilters(() => { });

        _filterService.ActiveGlobalSearch.Should().BeNull();
        _filterService.IsAdvancedFilterActive.Should().BeFalse();
    }

    [Fact]
    public void GetFilteredItems_WithGlobalSearch_ShouldMatchAmountAndDate()
    {
        var items = CreateTestItems();

        _filterService.SetAdvancedFilters(null, null, null, null, null, null, globalSearch: "1500");
        var amountResult = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);
        amountResult.Should().ContainSingle().Which.Id.Should().Be(1);

        _filterService.SetAdvancedFilters(
            null, null, null, null, null, null,
            globalSearch: items[0].Date.ToString("d", CultureInfo.CurrentCulture));
        var dateResult = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);
        dateResult.Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Fact]
    public void GetFilteredItems_WithMccDescriptionFilter_ShouldFilterByCategory()
    {
        var items = CreateTestItems();
        _filterService.SetAdvancedFilters(null, null, null, null, "Транспорт", null);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().HaveCount(1);
        result.First().MccDescription.Should().Be("Транспорт");
    }

    [Fact]
    public void GetFilteredItems_WithDuplicateFilter_ShouldReturnOnlyDuplicates()
    {
        var items = new List<FinanceItem>
        {
            CreateItem(1, OperacionTyps.OPLATA, 500, isPotentialDuplicate: true),
            CreateItem(2, OperacionTyps.OPLATA, 1000, isPotentialDuplicate: false),
            CreateItem(3, OperacionTyps.OPLATA, 200, isPotentialDuplicate: true),
        };
        _filterService.SetAdvancedFilters(null, null, null, null, null, null, showDuplicates: true);

        var result = _filterService.GetFilteredItems(items, OperacionTyps.None, out _, out _);

        result.Should().HaveCount(2);
        result.Should().AllSatisfy(x => x.IsPotentialDuplicate.Should().BeTrue());
    }

    [Fact]
    public void DataFiltredEvent_ShouldFireOnSetAdvancedFilters()
    {
        bool fired = false;
        _filterService.DataFiltred += (s, e) => fired = true;

        _filterService.SetAdvancedFilters(null, null, null, null, null, null);

        fired.Should().BeTrue();
    }

    [Fact]
    public void DataFiltredEvent_ShouldFireOnClearAdvancedFilters()
    {
        _filterService.SetAdvancedFilters(null, null, null, null, null, null);
        bool fired = false;
        _filterService.DataFiltred += (s, e) => fired = true;

        _filterService.ClearAdvancedFilters(() => { });

        fired.Should().BeTrue();
    }

    private List<FinanceItem> CreateTestItems()
    {
        return new List<FinanceItem>
        {
            CreateItem(1, OperacionTyps.OPLATA, 1500, new DateTime(2026, 2, 5), "Пятёрочка", "Продукты"),
            CreateItem(2, OperacionTyps.ZACHISLENIE, 2000, new DateTime(2026, 2, 15), "Зарплата"),
            CreateItem(3, OperacionTyps.NALICHNYE, 500, new DateTime(2026, 3, 1), "Снятие", "Банкомат"),
            CreateItem(4, OperacionTyps.UNREACHABLE, 100, new DateTime(2026, 2, 10), "Неизвестно"),
            CreateItem(5, OperacionTyps.OPLATA, 800, new DateTime(2026, 2, 20), "Такси", "Транспорт"),
        };
    }

    private FinanceItem CreateItem(int id, OperacionTyps type, decimal sum, DateTime? date = null, string? desc = null, string? mcc = null, bool isPotentialDuplicate = false)
    {
        return new FinanceItem
        {
            Id = id,
            OperationType = type,
            Sum = sum,
            Date = date ?? DateTime.Now,
            Description = desc,
            MccDescription = mcc,
            IsPotentialDuplicate = isPotentialDuplicate
        };
    }
}
