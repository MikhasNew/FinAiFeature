using Bunit;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Components.Models;
using EfcToXamarinAndroid.UI.Components.Pages;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace FinAiFeature.Tests;

public sealed class StubNavigationManager : NavigationManager
{
    public StubNavigationManager() => Initialize("https://localhost/", "https://localhost/");
    protected override void NavigateToCore(string uri, bool forceLoad) { }
    protected override void NavigateToCore(string uri, NavigationOptions options) { }
}

public class CreateDialogComponentTests
{
    private static MainViewModel CreateViewModel()
    {
        return new MainViewModel(
            new Mock<ISmsReader>().Object,
            new Mock<IFileService>().Object,
            new Mock<IDataService>().Object,
            new Mock<IUIService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IQrCodeService>().Object);
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        ctx.Services.AddSingleton<NavigationManager>(new StubNavigationManager());
        ctx.Services.AddSingleton(new Mock<ISnackbar>().Object);
        ctx.Services.AddSingleton(new Mock<IDialogService>().Object);
        ctx.Services.AddSingleton(new Mock<IQrCodeService>().Object);
        return ctx;
    }

    // The create dialog opens the editor editable (FinItemPage Editable=true
    // for new items, FullScreenFinItemDialog.OnInitializedAsync) and blocks
    // Sum<=0 saves (service-level guard covered in JourneysWave2Tests).
    // Here we verify the editable rendering contract of the editor itself.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FinItemPage_SumFieldReadOnly_FollowsEditableParameter(bool editable, bool expectReadOnly)
    {
        var ctx = CreateContext();
        try
        {
            var item = new FinanceItem { Id = 0, Sum = 0m, OperationType = OperacionTyps.OPLATA, Date = DateTime.Today };
            var vm = CreateViewModel();
            var cut = ctx.Render(builder =>
            {
                builder.OpenComponent<MudPopoverProvider>(0);
                builder.CloseComponent();
                builder.OpenComponent<FinItemPage>(1);
                builder.AddComponentParameter(2, "Item", item);
                builder.AddComponentParameter(3, "VM", vm);
                builder.AddComponentParameter(4, "Editable", editable);
                builder.CloseComponent();
            });

            cut.WaitForAssertion(() => cut.FindAll("input").Should().NotBeEmpty(), TimeSpan.FromSeconds(3));
            var inputs = cut.FindAll("input");
            if (expectReadOnly)
                inputs.Should().OnlyContain(i => i.HasAttribute("readonly"), "all fields are read-only when Editable=false");
            else
                inputs.Should().Contain(i => !i.HasAttribute("readonly"), "the Sum field (and others) are editable when Editable=true");
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }
}
