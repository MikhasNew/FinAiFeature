using EfcToXamarinAndroid.Core.Diagnostics;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace MauiAppWithMudBlazor.Services;

public sealed class MauiDiagnosticsFileSharer : IDiagnosticsFileSharer
{
    public async Task ShareAsync(string filePath, string title)
    {
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(filePath)
        });
    }
}
