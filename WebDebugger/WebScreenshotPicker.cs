using EfcToXamarinAndroid.Core.Diagnostics;
using Microsoft.JSInterop;

namespace WebDebugger;

/// <summary>
/// Browser-based image picker. <c>diagnostics.js</c> opens a hidden file input
/// and returns the selected images as base64 data.
/// </summary>
public sealed class WebScreenshotPicker : IScreenshotPicker
{
    private readonly IJSRuntime _js;

    public WebScreenshotPicker(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<IReadOnlyList<ScreenshotAttachment>> PickAsync(
        ScreenshotPickOptions options,
        CancellationToken cancellationToken = default)
    {
        options ??= new ScreenshotPickOptions();
        if (options.MaxCount <= 0)
        {
            return Array.Empty<ScreenshotAttachment>();
        }

        BrowserPickedImage[]? files;
        try
        {
            files = await _js.InvokeAsync<BrowserPickedImage[]?>(
                "finAi.pickImages",
                cancellationToken,
                options.MaxCount);
        }
        catch (JSException)
        {
            return Array.Empty<ScreenshotAttachment>();
        }
        catch (InvalidOperationException)
        {
            // JS interop is not available during prerendering.
            return Array.Empty<ScreenshotAttachment>();
        }

        if (files == null || files.Length == 0)
        {
            return Array.Empty<ScreenshotAttachment>();
        }

        var result = new List<ScreenshotAttachment>();
        foreach (var file in files)
        {
            if (result.Count >= options.MaxCount || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(file.Base64))
            {
                continue;
            }

            byte[] content;
            try
            {
                content = Convert.FromBase64String(file.Base64);
            }
            catch (FormatException)
            {
                continue;
            }

            if (content.LongLength > options.MaxFileBytes)
            {
                throw new InvalidOperationException(
                    "Скриншот слишком большой. Выберите изображение меньшего размера.");
            }

            result.Add(new ScreenshotAttachment
            {
                FileName = file.FileName ?? "screenshot",
                ContentType = file.ContentType ?? string.Empty,
                Content = content
            });
        }

        return result;
    }

    private sealed class BrowserPickedImage
    {
        public string? FileName { get; set; }

        public string? ContentType { get; set; }

        public string? Base64 { get; set; }
    }
}
