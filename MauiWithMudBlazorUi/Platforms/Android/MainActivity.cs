using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;

namespace MauiAppWithMudBlazor
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, WindowSoftInputMode = SoftInput.AdjustPan, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            AndroidEnvironment.UnhandledExceptionRaiser += (_, args) =>
                EfcToXamarinAndroid.Core.Diagnostics.DiagnosticsRuntime.Current?.LogFatal(
                    "Android.UnhandledExceptionRaiser",
                    args.Exception);

            base.OnCreate(savedInstanceState);
        }
    }
}
