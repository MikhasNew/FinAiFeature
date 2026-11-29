using Microsoft.JSInterop;
using MudBlazor;

namespace EfcToXamarinAndroid.UI.Services;

public static class ResponsiveDialogOptions
{
    public static async Task<DialogOptions> ForFormAsync(
        IJSRuntime jsRuntime,
        MaxWidth maxWidth = MaxWidth.Medium)
    {
        var fullScreen = await jsRuntime.InvokeAsync<bool>("finAi.isCompactViewport");
        return new DialogOptions
        {
            CloseOnEscapeKey = true,
            FullScreen = fullScreen,
            FullWidth = true,
            MaxWidth = maxWidth
        };
    }
}
