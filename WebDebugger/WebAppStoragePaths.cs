using EfcToXamarinAndroid.Core.Diagnostics;

namespace WebDebugger;

public sealed class WebAppStoragePaths : IAppStoragePaths
{
    public WebAppStoragePaths(string appDataDirectory)
    {
        AppDataDirectory = appDataDirectory;
    }

    public string AppDataDirectory { get; }

    public string Platform => "web";

    public string AppVersion =>
        typeof(WebAppStoragePaths).Assembly.GetName().Version?.ToString() ?? "dev";
}
