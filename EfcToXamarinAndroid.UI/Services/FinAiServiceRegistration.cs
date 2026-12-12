using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EfcToXamarinAndroid.UI.Services
{
    public enum FinAiHostLifetime { Singleton, Scoped }

    /// <summary>
    /// Shared DI registration used by BOTH hosts (MAUI + WebDebugger) so the
    /// service graph cannot drift between them (W2-23/I5). Platform services
    /// (ISmsReader, IFileService, IPermissionService, IUIService,
    /// IScreenshotPicker, diagnostics storage/sharer) stay host-registered;
    /// a platform IObligationReminderService registered AFTER this call wins
    /// over the NoOp default registered here.
    /// </summary>
    public static class FinAiServiceRegistration
    {
        public static IServiceCollection AddFinAiSharedServices(
            this IServiceCollection services,
            FinAiHostLifetime lifetime,
            AppConfiguration config)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(config);

            void Reg<TService, TImpl>() where TService : class where TImpl : class, TService
            {
                if (lifetime == FinAiHostLifetime.Singleton)
                    services.AddSingleton<TService, TImpl>();
                else
                    services.AddScoped<TService, TImpl>();
            }

            void RegFactory<TService>(Func<IServiceProvider, TService> factory) where TService : class
            {
                if (lifetime == FinAiHostLifetime.Singleton)
                    services.AddSingleton(factory);
                else
                    services.AddScoped(factory);
            }

            // Config is a plain object graph; singleton in both hosts (as before).
            services.AddSingleton(config);

            RegFactory<ReceiptParser>(sp => new ReceiptParser(config.ReceiptConfigurations));
            RegFactory<IQrCodeService>(sp => new QrCodeService(
                config,
                sp.GetRequiredService<ReceiptParser>(),
                sp.GetService<System.Net.Http.IHttpClientFactory>(),
                sp.GetService<IAppLogger>()));
            Reg<ObligationService, ObligationService>();
            Reg<IObligationReminderService, NoOpObligationReminderService>();
            Reg<OAuthService, OAuthService>();
            Reg<ReceiptProcessor, ReceiptProcessor>();
            Reg<IEmailService, EmailService>();
            Reg<IDataService, DataService>();
            Reg<MainViewModel, MainViewModel>();

            return services;
        }
    }
}
