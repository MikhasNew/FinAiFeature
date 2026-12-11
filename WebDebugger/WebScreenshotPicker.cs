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
        var report = await PickWithReportAsync(options, cancellationToken).ConfigureAwait(false);
        return report.Attachments;
    }

    public async Task<ScreenshotPickResult> PickWithReportAsync(
        ScreenshotPickOptions options,
        CancellationToken cancellationToken = default)
    {
        options ??= new ScreenshotPickOptions();
        if (options.MaxCount <= 0)
        {
            return new ScreenshotPickResult();
        }

        BrowserPickedImage[]? files;
        try
        {
            files = await _js.InvokeAsync<BrowserPickedImage[]?>(
                "finAi.pickImages",
                cancellationToken,
                options.MaxCount,
                options.MaxFileBytes);
        }
        catch (InvalidOperationException)
        {
            // JS interop is not available during prerendering; treat as "no pick".
            // A JSException is intentionally not swallowed here so the dialog can
            // distinguish a real picker error from the user cancelling.
            return new ScreenshotPickResult();
        }

        if (files == null || files.Length == 0)
        {
            return new ScreenshotPickResult();
        }

        var result = new List<ScreenshotAttachment>();
        var rejected = new List<string>();
        foreach (var file in files)
        {
            if (result.Count >= options.MaxCount || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!string.IsNullOrWhiteSpace(file.Error))
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: {file.Error}");
                continue;
            }

            if (string.IsNullOrWhiteSpace(file.Base64))
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: пустой файл");
                continue;
            }

            byte[] content;
            try
            {
                content = Convert.FromBase64String(file.Base64);
            }
            catch (FormatException)
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: повреждённые данные");
                continue;
            }

            if (content.LongLength > options.MaxFileBytes)
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: слишком большой файл");
                continue;
            }

            result.Add(new ScreenshotAttachment
            {
                FileName = file.FileName ?? "screenshot",
                ContentType = file.ContentType ?? string.Empty,
                Content = content
            });
        }

        return new ScreenshotPickResult { Attachments = result, RejectedReasons = rejected };
    }

    private sealed class BrowserPickedImage
    {
        public string? FileName { get; set; }

        public string? ContentType { get; set; }

        public string? Base64 { get; set; }

        public string? Error { get; set; }
    }
}
