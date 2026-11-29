using EfcToXamarinAndroid.Core.Diagnostics;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;

namespace MauiAppWithMudBlazor.Services;

public sealed class MauiAppStoragePaths : IAppStoragePaths
{
    public string AppDataDirectory => FileSystem.AppDataDirectory;

    public string Platform => DeviceInfo.Platform.ToString().ToLowerInvariant();

    public string AppVersion => AppInfo.Current.VersionString;
}
