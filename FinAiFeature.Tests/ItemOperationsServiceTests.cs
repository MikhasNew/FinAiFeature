using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinAiFeature.Tests;

public class ItemOperationsServiceTests
{
    private readonly ItemOperationsService _service =
        new(Mock.Of<IQrCodeService>());

    [Fact]
    public void GetMccDescriptionByCode_ShouldPreferCanonicalDictionaryOverTransactionHistory()
    {
        var existingItems = new[]
        {
            new FinanceItem { MCC = 5411, MccDescription = "Legacy description" }
        };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var result = _service.GetMccDeskriptonsByCode(5411, existingItems, mccDictionary);

        result.Should().Be("Grocery stores");
    }

    [Fact]
    public void GetMccCodeByDescription_ShouldUseDictionaryCaseInsensitively()
    {
        var existingItems = new[]
        {
            new FinanceItem { MCC = 5499, MccDescription = "grocery stores" }
        };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var result = _service.GetMccCodesByDeskription("GROCERY STORES", existingItems, mccDictionary);

        result.Should().Be(5411);
    }

    [Fact]
    public void TryGetMccCodeByDescription_Miss_ReturnsFalse()
    {
        var existingItems = new[] { new FinanceItem { MCC = 5411, MccDescription = "Grocery stores" } };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var found = _service.TryGetMccCodeByDescription("Unknown category", existingItems, mccDictionary, out var code, 5411);

        found.Should().BeFalse();
        code.Should().Be(0);
        _service.GetMccCodesByDeskription("Unknown category", existingItems, mccDictionary).Should().Be(0);
    }

    [Fact]
    public void TryGetMccDescriptionByCode_Miss_ReturnsFalse()
    {
        var existingItems = new[] { new FinanceItem { MCC = 5411, MccDescription = "Grocery stores" } };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var found = _service.TryGetMccDescriptionByCode(9999, existingItems, mccDictionary, out var description);

        found.Should().BeFalse();
        description.Should().BeNull();
        _service.GetMccDeskriptonsByCode(9999, existingItems, mccDictionary).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryGetMccCodeByDescription_EmptyInput_ReturnsFalseWithoutHistoryMatch(string? input)
    {
        var existingItems = new[]
        {
            new FinanceItem { MCC = 7777, MccDescription = "" },
            new FinanceItem { MCC = 5411, MccDescription = "Grocery stores" }
        };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var found = _service.TryGetMccCodeByDescription(input, existingItems, mccDictionary, out var code);

        found.Should().BeFalse();
        code.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void TryGetMccDescriptionByCode_NonPositiveCode_ReturnsFalseWithoutHistoryMatch(int input)
    {
        var existingItems = new[] { new FinanceItem { MCC = 0, MccDescription = "Grocery stores" } };
        var mccDictionary = new Dictionary<int, string> { [5411] = "Grocery stores" };

        var found = _service.TryGetMccDescriptionByCode(input, existingItems, mccDictionary, out var description);

        found.Should().BeFalse();
        description.Should().BeNull();
    }

    [Fact]
    public void TryGetMccCodeByDescription_DuplicateDescription_PreservesCurrentCode()
    {
        const string duplicate = "Товары длительного пользования";
        var mccDictionary = new Dictionary<int, string> { [5099] = duplicate, [5199] = duplicate };
        var existingItems = Array.Empty<FinanceItem>();

        var found = _service.TryGetMccCodeByDescription(duplicate, existingItems, mccDictionary, out var code, 5199);

        found.Should().BeTrue();
        code.Should().Be(5199);
    }

    [Fact]
    public void TryGetMccCodeByDescription_HistoryOnly_FindsCodeAndDescription()
    {
        var existingItems = new[] { new FinanceItem { MCC = 5812, MccDescription = "Restaurants" } };
        var mccDictionary = new Dictionary<int, string>();

        _service.TryGetMccCodeByDescription("restaurants", existingItems, mccDictionary, out var code).Should().BeTrue();
        code.Should().Be(5812);
        _service.TryGetMccDescriptionByCode(5812, existingItems, mccDictionary, out var desc).Should().BeTrue();
        desc.Should().Be("Restaurants");
    }
}
