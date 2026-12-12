using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Services;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinAiFeature.Tests;

public class SmsProcessingServiceTests
{
    [Theory]
    [InlineData("2 400.00 RUB", 2400f)]
    [InlineData("2 400 RUB", 2400f)]
    [InlineData("2\u00A0400,50 RUB", 2400.5f)]
    [InlineData("2\u202F400 BYN", 2400f)]
    [InlineData("2.400,50 RUB", 2400.5f)]
    [InlineData("2,400.50 BYN", 2400.5f)]
    [InlineData("2400.50 RUB", 2400.5f)]
    public async Task SmsTransactionParser_ShouldParseCurrencyAmountsWithThousandsSeparators(
        string amount,
        decimal expectedSum)
    {
        var bank = new BankConfiguration
        {
            SmsNumber = "Test-Bank",
            SmsParseRegex = new SmsParseRegex
            {
                OperacionTyp = "(?<=Type:)[A-Za-z]+",
                Sum = @"(([0-9]{1,}.[0-9]{1,})(?= BYN\b| RUB\b))",
                Karta = "Karta:([0-9]{4})",
                Date = "(\\d\\d\\.\\d\\d\\.\\d\\d\\d\\d\\s\\d\\d:\\d\\d:\\d\\d)",
                Descripton = "Description:([^\\n]+)",
                Mcc = "MCC:(\\d{4})",
                Balance = "Balance:([ 0-9.]+)"
            }
        };
        var sms = new Sms();
        sms.setAddress("Test-Bank");
        sms.setMsg($"Type:Unknown\n{amount}\n22.11.2026 12:34:56");

        var result = await new SmsTransactionParser().ParseAsync(
            new List<Sms> { sms },
            new List<BankConfiguration> { bank });

        result.Should().ContainSingle();
        result[0].Sum.Should().Be(expectedSum);
    }

    [Fact]
    public async Task SmsTransactionParser_UnknownOperation_ShouldCreateUnreachableItem()
    {
        var bank = new BankConfiguration
        {
            Name = "Test",
            SmsNumber = "Test-Bank",
            PaymentTemplates = new[] { "Spisanie" },
            DepositTemplates = new[] { "Popolnenie" },
            CashTemplates = new[] { "Nalichnie" },
            SmsParseRegex = new SmsParseRegex
            {
                OperacionTyp = "(?<=(Karta [0-9 ]{1,}\\n))[a-zA-Z ]{1,}",
                Sum = "(?<=Summa:)([ 0-9.]{1,})",
                Karta = "(?<=(Karta[0-9 ]{1,}.))([0-9]{1,4})",
                Date = "(\\d\\d\\.\\d\\d\\.\\d\\d\\d\\d\\s\\d\\d:\\d\\d:\\d\\d)",
                Descripton = "(.{1,}\\n)",
                Mcc = "(?<=MCC:)(\\d\\d\\d\\d)",
                Balance = "(?<=Ostatok:)([ 0-9.]{1,})"
            }
        };
        var sms = new Sms();
        sms.setAddress("Test-Bank");
        sms.setMsg("Karta 1234\nNeizvestno\n22.11.2026 12:34:56");

        var parser = new SmsTransactionParser();
        var result = await parser.ParseAsync(new List<Sms> { sms }, new List<BankConfiguration> { bank });

        result.Should().ContainSingle();
        result[0].OperacionTyp.Should().Be(OperacionTyps.UNREACHABLE);
        result[0].UnreachableOperacionTyp.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task CheckPermissions_ShouldUsePermissionReturnedByRequest()
    {
        var smsReader = new Mock<ISmsReader>();
        var permission = new Mock<IPermissionService>();
        var dataService = new Mock<IDataService>();
        var uiService = new Mock<IUIService>();

        permission.Setup(x => x.CheckSmsPermissionAsync())
            .ReturnsAsync(PermissionStatus.Denied);
        permission.Setup(x => x.RequestSmsPermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageReadPermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageWritePermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);

        var service = new SmsProcessingService(
            smsReader.Object,
            permission.Object,
            dataService.Object,
            uiService.Object,
            new AppConfiguration { Banks = new List<BankConfiguration>() });

        var granted = await service.CheckPermissionsAsync();

        granted.Should().BeTrue();
        permission.Verify(x => x.RequestSmsPermissionAsync(), Times.Once);
    }

    [Fact]
    public async Task ProcessSmsData_ShouldNotReadSmsWhenPermissionDenied()
    {
        var smsReader = new Mock<ISmsReader>();
        smsReader.SetupGet(x => x.SmsAvailable).Returns(true);
        var permission = new Mock<IPermissionService>();
        var dataService = new Mock<IDataService>();
        var uiService = new Mock<IUIService>();

        permission.Setup(x => x.CheckSmsPermissionAsync())
            .ReturnsAsync(PermissionStatus.Denied);
        permission.Setup(x => x.RequestSmsPermissionAsync())
            .ReturnsAsync(PermissionStatus.Denied);
        permission.Setup(x => x.CheckStorageReadPermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageWritePermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);

        var service = new SmsProcessingService(
            smsReader.Object,
            permission.Object,
            dataService.Object,
            uiService.Object,
            new AppConfiguration { Banks = new List<BankConfiguration>() });

        await service.ProcessSmsDataAsync();

        smsReader.Verify(x => x.GetAllSmsAsync(It.IsAny<List<BankConfiguration>>()), Times.Never);
        uiService.Verify(x => x.ShowToastAsync("Разрешение на чтение SMS не предоставлено"), Times.Once);
    }
}
