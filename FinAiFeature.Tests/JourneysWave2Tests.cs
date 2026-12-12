using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.UI.Components.Models;
using EfcToXamarinAndroid.UI.Services;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinAiFeature.Tests;

public class JourneysWave2Tests
{
    // ---- create-dialog Sum>0 validation (service-level equivalent of W2-22) ----

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task CreateItem_NonPositiveSum_RejectedBeforeSave(decimal sum)
    {
        var qr = new Mock<IQrCodeService>();
        var service = new ItemOperationsService(qr.Object);
        var item = new FinanceItem { OperationType = OperacionTyps.OPLATA, Sum = sum, Date = DateTime.Today };
        var act = async () => await service.UpdateItemValueAsync(0, item);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task CreateItem_PositiveSum_PassesValidation()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"finai-create-{Guid.NewGuid():N}.db");
        DatesRepositorio.DbPathOverride = dbPath;
        DatesRepositorio.ClearStaticDataForTests();
        try
        {
            await DatesRepositorio.SetDatasFromDB();
            var qr = new Mock<IQrCodeService>();
            var service = new ItemOperationsService(qr.Object);
            var item = new FinanceItem { OperationType = OperacionTyps.OPLATA, Sum = 25m, Date = DateTime.Today, Description = "New" };
            await service.UpdateItemValueAsync(0, item);
            DatesRepositorio.DataItems.Should().ContainSingle(x => x.Descripton == "New");
        }
        finally
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            try { File.Delete(dbPath); } catch { }
        }
    }

    // ---- startup with SMS permission denied still loads DB ----

    [Fact]
    public async Task Initialize_PermissionDenied_StillLoadsDbItems()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"finai-startup-{Guid.NewGuid():N}.db");
        DatesRepositorio.DbPathOverride = dbPath;
        DatesRepositorio.ClearStaticDataForTests();
        try
        {
            await DatesRepositorio.SetDatasFromDB();
            await DatesRepositorio.AddDatas(new List<DataItem>
            {
                new(OperacionTyps.OPLATA, DateTime.Today) { Sum = 77m, Descripton = "SEEDED" }
            });
            DatesRepositorio.ClearStaticDataForTests();

            var reader = new Mock<ISmsReader>();
            reader.Setup(x => x.GetAllSmsAsync(It.IsAny<List<BankConfiguration>>())).ReturnsAsync(new List<Sms>());
            var permission = new Mock<IPermissionService>();
            permission.Setup(x => x.CheckSmsPermissionAsync()).ReturnsAsync(PermissionStatus.Denied);
            permission.Setup(x => x.RequestSmsPermissionAsync()).ReturnsAsync(PermissionStatus.Denied);
            permission.Setup(x => x.CheckStorageReadPermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
            permission.Setup(x => x.CheckStorageWritePermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
            var dataService = new Mock<IDataService>();
            var ui = new Mock<IUIService>();

            var service = new SmsProcessingService(reader.Object, permission.Object, dataService.Object, ui.Object,
                new AppConfiguration { Banks = new List<BankConfiguration>() });

            var callbackInvoked = false;
            await service.InitializeAsync(
                () => { callbackInvoked = true; return Task.CompletedTask; },
                () => Task.CompletedTask,
                _ => { },
                _ => { });

            callbackInvoked.Should().BeTrue("finance items load callback must run even when SMS permission is denied");
            DatesRepositorio.DataItems.Should().ContainSingle(x => x.Descripton == "SEEDED");
        }
        finally
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            try { File.Delete(dbPath); } catch { }
        }
    }

    // ---- Web: SMS unavailable honesty ----

    [Fact]
    public void WebSmsReader_ReportsUnavailable()
    {
        var reader = new WebSmsReader();
        reader.SmsAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessSmsData_WebHost_ReportsSmsUnavailable_NotFalseSuccess()
    {
        var permission = new Mock<IPermissionService>();
        permission.Setup(x => x.CheckSmsPermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageReadPermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageWritePermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        var dataService = new Mock<IDataService>();
        var ui = new Mock<IUIService>();
        string? toast = null;
        ui.Setup(x => x.ShowToastAsync(It.IsAny<string>())).Callback<string>(m => toast = m).Returns(Task.CompletedTask);

        var service = new SmsProcessingService(new WebSmsReader(), permission.Object, dataService.Object, ui.Object,
            new AppConfiguration { Banks = new List<BankConfiguration>() });

        await service.ProcessSmsDataAsync();

        toast.Should().NotBeNull();
        toast!.Should().Contain("недоступен");
        service.LastProcessedCount.Should().Be(0);
        service.SmsAvailable.Should().BeFalse();
    }
}
