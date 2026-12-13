using System.Text.Json;
using Bunit;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Infrastructure;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Components.Pages;
using EfcToXamarinAndroid.UI.Services;
using FinAiFeature.Tests.Diagnostics;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace FinAiFeature.Tests;

/// <summary>
/// Regression guards for bugs found during the 2026-12 review/session that had
/// no dedicated test: MAUI Release black screen (unbundled
/// Microsoft.Extensions.Http assembly), ILogger bridge dropping
/// scopes/EventId/structured state, schema-version blind reads, nested
/// correlation ParentId never emitted, JsonlLogStore ctor throwing into
/// startup, drawer focus, single Settings save, NotFound routes, and the
/// EF pending-model-changes warning downgrade.
/// </summary>
public class SessionBlackScreenGuardTests
{
    // 2026-12-12: the MAUI Release APK did not bundle Microsoft.Extensions.Http,
    // and resolving IQrCodeService via IHttpClientFactory at first render hung
    // the Blazor circuit on a black screen. Guard the assembly graph directly:
    // host-parity DI tests on net8 cannot see Android bundling failures.
    [Fact]
    public void CoreAssembly_DoesNotReferenceMicrosoftExtensionsHttp()
    {
        typeof(QrCodeService).Assembly.GetReferencedAssemblies()
            .Select(r => r.Name)
            .Should().NotContain("Microsoft.Extensions.Http");
    }

    [Fact]
    public void UiAssembly_DoesNotReferenceMicrosoftExtensionsHttp()
    {
        typeof(FinAiServiceRegistration).Assembly.GetReferencedAssemblies()
            .Select(r => r.Name)
            .Should().NotContain("Microsoft.Extensions.Http");
    }

    [Fact]
    public void QrService_ResolvesFromSharedRegistration_WithoutHttpClientServices()
    {
        var services = new ServiceCollection();
        var config = new AppConfiguration
        {
            Banks = new List<BankConfiguration>(),
            ReceiptConfigurations = new List<ReceiptConfiguration>()
        };
        services.AddFinAiSharedServices(FinAiHostLifetime.Singleton, config);
        using var provider = services.BuildServiceProvider();

        // No AddHttpClient() anywhere: this must still resolve (plain HttpClient inside).
        provider.GetService<IQrCodeService>().Should().NotBeNull();
    }

    [Fact]
    public void QrCodeServiceSource_DoesNotUseHttpClientFactory()
    {
        var root = SessionSourceContract.FindRepoRoot();
        var service = File.ReadAllText(Path.Combine(
            root, "EfcToXamarinAndroid", "Services", "QrCodeService.cs"));
        var registration = File.ReadAllText(Path.Combine(
            root, "EfcToXamarinAndroid.UI", "Services", "FinAiServiceRegistration.cs"));

        service.Should().NotContain("IHttpClientFactory");
        registration.Should().NotContain("IHttpClientFactory");
    }
}

public class SessionLoggerProviderTests
{
    private sealed class FakeAppLogger : IAppLogger
    {
        public List<(string Level, string Event, string Message, IReadOnlyDictionary<string, object?>? Context)> Calls { get; } = new();

        public string SessionId => "test";
        public string? CurrentScreen => null;
        public string? CurrentCorrelationId => null;
        public void SetScreen(string? screen) { }
        public void LogDebug(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Debug", eventName, message, context));
        public void LogInfo(string eventName, string message, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Info", eventName, message, context));
        public void LogWarning(string eventName, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Warning", eventName, message, context));
        public void LogError(string eventName, Exception exception, string? message = null, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Error", eventName, message ?? string.Empty, context));
        public void LogError(string eventName, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Error", eventName, message, context));
        public void LogFatal(string eventName, Exception? exception, string? message = null, IReadOnlyDictionary<string, object?>? context = null) => Calls.Add(("Fatal", eventName, message ?? string.Empty, context));
        public void Breadcrumb(string action, IReadOnlyDictionary<string, object?>? data = null) { }
        public IDisposable BeginCorrelation(string name) => new Noop();

        private sealed class Noop : IDisposable { public void Dispose() { } }
    }

    private static (ILogger Logger, FakeAppLogger Fake) Create()
    {
        var fake = new FakeAppLogger();
        var provider = new DiagnosticsLoggerProvider(fake, new DiagnosticsOptions { Enabled = true });
        return (provider.CreateLogger("My.Category"), fake);
    }

    [Fact]
    public void ScopeEventIdAndStructuredState_ArePropagated()
    {
        var (logger, fake) = Create();
        var state = new List<KeyValuePair<string, object?>>
        {
            new("{OriginalFormat}", "pay {Sum}"),
            new("Sum", 1500)
        };

        using (logger.BeginScope("checkout"))
        {
            logger.Log(LogLevel.Warning, new EventId(42, "Answer"), state, null, static (s, _) => "pay 1500");
        }

        fake.Calls.Should().ContainSingle();
        var ctx = fake.Calls[0].Context;
        ctx.Should().NotBeNull();
        ctx!["eventId"].Should().Be(42);
        ctx["eventName"].Should().Be("Answer");
        ctx["Sum"].Should().Be(1500);
        ctx["scopes"].Should().Be("checkout");
        ctx.Should().NotContainKey("{OriginalFormat}");
    }

    [Fact]
    public void NestedScopes_AreOrderedOuterToInnerAndRemovedOnDispose()
    {
        var (logger, fake) = Create();

        using (logger.BeginScope("outer"))
        using (logger.BeginScope("inner"))
        {
            logger.LogWarning("inside");
        }

        logger.LogWarning("outside");

        fake.Calls.Should().HaveCount(2);
        fake.Calls[0].Context!["scopes"].Should().Be("outer > inner");
        (fake.Calls[1].Context?.ContainsKey("scopes") ?? false).Should().BeFalse();
    }
}

public class SessionDiagnosticsStoreTests
{
    [Fact]
    public async Task JsonlLogStoreCtor_DoesNotThrow_WhenLogsDirectoryIsExistingFile()
    {
        using var context = new TestDiagnosticsContext();
        var blockerFile = context.Options.LogsDirectory;
        Directory.CreateDirectory(Path.GetDirectoryName(blockerFile)!);
        await File.WriteAllTextAsync(blockerFile, "not a directory");

        // Startup must survive: diagnostics degrade to no-op writes.
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));
        store.Enqueue(new LogRecord { Event = "Test.Event", Message = "hello" });

        var flush = store.FlushAsync(TimeSpan.FromSeconds(5));
        var done = await Task.WhenAny(flush, Task.Delay(TimeSpan.FromSeconds(10)));
        done.Should().Be(flush, "flush must complete even when storage is unavailable");
        await flush;
    }

    [Fact]
    public async Task JsonlLogStore_ReadRecent_SkipsFutureSchemaRecords()
    {
        using var context = new TestDiagnosticsContext();
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        store.Enqueue(new LogRecord { Schema = 999, Event = "Future.Record", Message = "from the future" });
        store.Enqueue(new LogRecord { Schema = 1, Event = "Current.Record", Message = "readable" });
        await store.FlushAsync(TimeSpan.FromSeconds(5));

        var records = await store.ReadRecentAsync(10);

        records.Should().ContainSingle();
        records[0].Event.Should().Be("Current.Record");
    }

    [Fact]
    public async Task FeedbackStore_ReadAll_SkipsFutureSchemaRecords()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        await store.AppendAsync(new FeedbackRecord { Schema = 999, Message = "future" });
        await store.AppendAsync(new FeedbackRecord { Schema = 1, Message = "current" });

        var records = await store.ReadAllAsync();

        records.Should().ContainSingle();
        records[0].Message.Should().Be("current");
    }

    [Fact]
    public async Task NestedCorrelation_LogRecordCarriesParentCorrelationId()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        string outerId;
        using (service.BeginCorrelation("outer"))
        {
            outerId = service.CurrentCorrelationId!;
            using (service.BeginCorrelation("inner"))
            {
                service.LogInfo("Test.Event", "hello");
            }
        }

        await service.FlushAsync();

        var file = Directory.GetFiles(context.Options.LogsDirectory, "app-*.jsonl")
            .OrderByDescending(f => f)
            .First();
        var line = (await File.ReadAllLinesAsync(file))
            .First(l => l.Contains("Test.Event", StringComparison.Ordinal));
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        string? Prop(string name) => root.EnumerateObject()
            .First(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value.GetString();
        Prop("ParentCorrelationId").Should().Be(outerId);
        Prop("CorrelationId").Should().NotBe(outerId);
    }
}

public class SessionMigrationGuardTests
{
    // EF9 unify (5d0cec9) downgraded PendingModelChangesWarning because the
    // hand-written migrations lag the snapshot; DatabaseMigrator healing owns
    // convergence. Removing the downgrade must fail loudly here, not hang UI.
    [Fact]
    public async Task Migrator_OnFreshDb_CompletesWithoutPendingChangesException()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"finai-migrator-{Guid.NewGuid():N}.db");
        try
        {
            await DatabaseMigrator.MigrateAsync(dbPath);

            await using var ctx = new DataItemContext(dbPath);
            (await ctx.Cats.CountAsync()).Should().Be(0);
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            {
                try { File.Delete(dbPath + suffix); } catch { /* best effort */ }
            }
        }
    }
}

public class SessionDrawerFocusTests
{
    [Fact]
    public async Task FilterDrawer_OnOpen_RemembersActiveElementForFocusRestore()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        var vm = new MainViewModel(
            new Mock<ISmsReader>().Object,
            new Mock<IFileService>().Object,
            new Mock<IDataService>().Object,
            new Mock<IUIService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IQrCodeService>().Object);
        ctx.Services.AddSingleton(vm);
        var module = ctx.JSInterop.SetupModule("./_content/EfcToXamarinAndroid.UI/js/focusTrap.js");

        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<FilterDrawer>(1);
            builder.AddComponentParameter(2, "Open", true);
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() => module.VerifyInvoke("rememberActive"), TimeSpan.FromSeconds(3));
        await ctx.DisposeAsync();
    }
}

/// <summary>
/// Source-contract guards for UI-level regressions that are impractical to
/// render in bUnit (full Settings/Routes trees pull in concrete host
/// services). These fail if the specific regression reappears in markup.
/// </summary>
public static class SessionSourceContract
{
    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "FinAiFeature.sln")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("tests must run inside the repo checkout");
        return dir!.FullName;
    }
}

public class SessionUiContractTests
{
    [Fact]
    public void Routes_BothHosts_DefineNotFound()
    {
        var root = SessionSourceContract.FindRepoRoot();
        var ui = File.ReadAllText(Path.Combine(
            root, "EfcToXamarinAndroid.UI", "Components", "Routes.razor"));
        var maui = File.ReadAllText(Path.Combine(root, "MauiWithMudBlazorUi", "Routes.razor"));

        ui.Should().Contain("<NotFound>");
        maui.Should().Contain("<NotFound>");
        ui.Should().Contain("Страница не найдена");
        maui.Should().Contain("Страница не найдена");
    }

    [Fact]
    public void Settings_HasSingleSaveButton()
    {
        var root = SessionSourceContract.FindRepoRoot();
        var settings = File.ReadAllText(Path.Combine(
            root, "EfcToXamarinAndroid.UI", "Components", "Pages", "Settings.razor"));

        var saveButtons = settings.Split(">Сохранить</MudButton>").Length - 1;
        saveButtons.Should().Be(1, "one Save must persist the whole config; a second section Save caused half-saved edits");
        settings.Should().NotContain("SaveDiagnostics");
    }
}
