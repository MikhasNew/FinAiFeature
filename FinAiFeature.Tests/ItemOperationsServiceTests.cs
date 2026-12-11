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
}
