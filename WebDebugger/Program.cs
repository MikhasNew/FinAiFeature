using EfcToXamarinAndroid.UI.Components;
using MudBlazor.Services;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.Core.Diagnostics;
using WebDebugger;
using EfcToXamarinAndroid.UI.Services;
using EfcToXamarinAndroid.Core;

// Fix encoding for Russian characters
Console.OutputEncoding = System.Text.Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
EfcToXamarinAndroid.Core.Configs.GoogleAuthConfig.Load(builder.Environment.ContentRootPath);
// Also check root for google_secrets if starting from subfolder
EfcToXamarinAndroid.Core.Configs.GoogleAuthConfig.Load(System.IO.Path.Combine(builder.Environment.ContentRootPath, ".."));

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();

// Core Services
builder.Services.AddScoped<IDataService, DataService>();
builder.Services.AddScoped<MainViewModel>();


// Web Stubs
builder.Services.AddSingleton<ISmsReader, WebSmsReader>();
builder.Services.AddScoped<IFileService, WebFileService>();
builder.Services.AddScoped<IScreenshotPicker, WebScreenshotPicker>();
builder.Services.AddScoped<IUIService, WebUIService>();
builder.Services.AddScoped<IQrCodeService, QrCodeService>();
builder.Services.AddSingleton<EfcToXamarinAndroid.UI.Services.ObligationService>();
builder.Services.AddSingleton<EfcToXamarinAndroid.UI.Services.IObligationReminderService, EfcToXamarinAndroid.UI.Services.NoOpObligationReminderService>();
builder.Services.AddSingleton<IPermissionService, WebPermissionService>();

// Email & Receipt Services
builder.Services.AddSingleton(provider => EfcToXamarinAndroid.Core.Configs.ManagerCore.ConfigurationManager.ConfigManager.BankConfigurationFromJson);

// Local-only structured diagnostics shared by the web host and the Razor UI.
var diagnosticsPaths = new WebAppStoragePaths(Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "FinAiFeature",
    "web"));
var diagnosticsSettings = EfcToXamarinAndroid.Core.Configs.ManagerCore.ConfigurationManager
    .ConfigManager.BankConfigurationFromJson?.Diagnostics ?? new DiagnosticsSettings();
var diagnosticsOptions = new DiagnosticsOptions
{
    RootDirectory = Path.Combine(diagnosticsPaths.AppDataDirectory, "diagnostics"),
    Enabled = diagnosticsSettings.Enabled,
    AttachDiagnosticsByDefault = diagnosticsSettings.AttachDiagnosticsByDefault,
    PrivacyMode = diagnosticsSettings.ToPrivacyMode(),
    MaxLogFiles = Math.Max(1, diagnosticsSettings.MaxLogFiles),
    RetentionDays = Math.Max(1, diagnosticsSettings.RetentionDays)
};
var diagnostics = new DiagnosticsService(diagnosticsOptions, diagnosticsPaths);
builder.Services.AddSingleton<IAppStoragePaths>(diagnosticsPaths);
builder.Services.AddSingleton(diagnosticsOptions);
builder.Services.AddSingleton(diagnostics);
builder.Services.AddSingleton<IAppLogger>(diagnostics);
builder.Services.AddSingleton<IDiagnosticsFileSharer, NoOpDiagnosticsFileSharer>();
builder.Logging.AddProvider(new DiagnosticsLoggerProvider(diagnostics, diagnosticsOptions));
// Assuming ReceiptParser needs a list of ReceiptConfigurations which is inside AppConfiguration now
builder.Services.AddScoped<EfcToXamarinAndroid.Core.Parsers.ReceiptParser>(provider => 
{
    var config = provider.GetRequiredService<EfcToXamarinAndroid.Core.Configs.ManagerCore.AppConfiguration>();
    return new EfcToXamarinAndroid.Core.Parsers.ReceiptParser(config.ReceiptConfigurations);
});
builder.Services.AddScoped<EfcToXamarinAndroid.Core.Services.ReceiptProcessor>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<OAuthService>();

// Seed Mock Data for Debugging
// EfcToXamarinAndroid.UI.Services.MockDataHelper.SeedMockData();

var app = builder.Build();

DiagnosticsRuntime.Initialize(diagnostics);

AppDomain.CurrentDomain.UnhandledException += (_, args) =>
    diagnostics.LogFatal("AppDomain.UnhandledException", args.ExceptionObject as Exception);

TaskScheduler.UnobservedTaskException += (_, args) =>
{
    diagnostics.LogFatal("TaskScheduler.UnobservedTaskException", args.Exception);
    args.SetObserved();
};

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception exception)
    {
        diagnostics.LogFatal(
            "Web.PipelineUnhandled",
            exception,
            $"{context.Request.Method} {context.Request.Path}",
            new Dictionary<string, object?>
            {
                ["method"] = context.Request.Method,
                ["path"] = context.Request.Path.Value,
                ["statusCode"] = context.Response.StatusCode
            });
        throw;
    }
});


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapStaticAssets();

// WebDebugger is a local development host: diagnostic exports are loopback-only.
Func<HttpContext, bool> isLoopbackRequest = static context =>
{
    var remote = context.Connection.RemoteIpAddress;
    if (remote != null && System.Net.IPAddress.IsLoopback(remote))
    {
        return true;
    }

    var host = context.Request.Host.Host;
    return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
           (System.Net.IPAddress.TryParse(host, out var hostIp) && System.Net.IPAddress.IsLoopback(hostIp));
};

app.MapGet("/api/diagnostics/export", async (HttpContext httpContext, DiagnosticsService service) =>
{
    if (!isLoopbackRequest(httpContext))
    {
        return Results.NotFound();
    }

    var path = await service.ExportZipAsync();
    return Results.File(path, "application/zip", Path.GetFileName(path));
});
app.MapGet(
    "/api/diagnostics/feedback/{feedbackId}/export",
    async (HttpContext httpContext, string feedbackId, bool includeScreenshots, DiagnosticsService service) =>
    {
        if (!isLoopbackRequest(httpContext))
        {
            return Results.NotFound();
        }

        var path = await service.ExportFeedbackAsync(feedbackId, includeScreenshots);
        return Results.File(path, "application/zip", Path.GetFileName(path));
    });
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();


