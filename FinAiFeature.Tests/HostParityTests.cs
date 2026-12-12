using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using Xunit;

namespace FinAiFeature.Tests;

/// <summary>
/// W2-23 host-parity smoke test: every type injected by UI components must
/// resolve under BOTH host profiles (MAUI singleton / Web scoped) built from
/// the shared registration extension plus platform fakes.
/// Allow-listed platform placeholders: ISmsReader (Dummy/Web), IFileService,
/// IScreenshotPicker, IUIService, IPermissionService, IDialogService,
/// ISnackbar (MudBlazor-provided in real hosts), IJSRuntime (host-provided).
/// </summary>
public class HostParityTests
{
    private static readonly Type[] InjectedTypes =
    {
        typeof(MainViewModel),
        typeof(ISmsReader),
        typeof(IFileService),
        typeof(IPermissionService),
        typeof(IUIService),
        typeof(IQrCodeService),
        typeof(IEmailService),
        typeof(OAuthService),
        typeof(ObligationService),
        typeof(IObligationReminderService),
        typeof(IDataService),
        typeof(DiagnosticsService),
        typeof(IAppLogger),
        typeof(IAppStoragePaths),
        typeof(IDiagnosticsFileSharer),
        typeof(IDialogService),
        typeof(ISnackbar),
        typeof(NavigationManager),
    };

    private static ServiceProvider BuildProfile(FinAiHostLifetime lifetime)
    {
        var services = new ServiceCollection();
        var config = new AppConfiguration
        {
            Banks = new List<BankConfiguration>(),
            ReceiptConfigurations = new List<ReceiptConfiguration>()
        };

        // Platform-provided instances (fakes stand in for MAUI/Web impls).
        services.AddSingleton(new Mock<ISmsReader>().Object);
        services.AddSingleton(new Mock<IFileService>().Object);
        services.AddSingleton(new Mock<IPermissionService>().Object);
        services.AddSingleton(new Mock<IUIService>().Object);
        services.AddSingleton(new Mock<IScreenshotPicker>().Object);
        services.AddSingleton(new Mock<IDialogService>().Object);
        services.AddSingleton(new Mock<ISnackbar>().Object);
        services.AddSingleton<NavigationManager>(new StubNavigationManager());

        // Diagnostics (real service on temp dirs, as both hosts register it).
        var root = Path.Combine(Path.GetTempPath(), $"finai-parity-{Guid.NewGuid():N}");
        var paths = new Mock<IAppStoragePaths>();
        paths.SetupGet(p => p.AppDataDirectory).Returns(root);
        paths.SetupGet(p => p.Platform).Returns("test");
        paths.SetupGet(p => p.AppVersion).Returns("test");
        var diagnostics = new DiagnosticsService(
            new DiagnosticsOptions { RootDirectory = Path.Combine(root, "diagnostics"), Enabled = true },
            paths.Object);
        services.AddSingleton<IAppStoragePaths>(paths.Object);
        services.AddSingleton<IDiagnosticsFileSharer>(new Mock<IDiagnosticsFileSharer>().Object);
        services.AddSingleton(diagnostics);
        services.AddSingleton<IAppLogger>(diagnostics);

        services.AddFinAiSharedServices(lifetime, config);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void MauiProfile_EveryInjectedTypeResolves()
    {
        using var provider = BuildProfile(FinAiHostLifetime.Singleton);
        foreach (var type in InjectedTypes)
            provider.GetService(type).Should().NotBeNull($"MAUI profile must resolve {type.Name}");
    }

    [Fact]
    public void WebProfile_EveryInjectedTypeResolvesInScope()
    {
        using var provider = BuildProfile(FinAiHostLifetime.Scoped);
        using var scope = provider.CreateScope();
        foreach (var type in InjectedTypes)
            scope.ServiceProvider.GetService(type).Should().NotBeNull($"Web profile must resolve {type.Name}");
    }
}
