using EfcToXamarinAndroid.Core.Diagnostics;
using Microsoft.Maui.Storage;

namespace MauiAppWithMudBlazor.Services;

/// <summary>
/// Native image picker for the MAUI host. Uses the system file picker filtered
/// to images so the user can select one or several screenshots from the gallery.
/// </summary>
public sealed class MauiScreenshotPicker : IScreenshotPicker
{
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

        var pickOptions = new PickOptions
        {
            PickerTitle = options.Title,
            FileTypes = FilePickerFileType.Images
        };

        IEnumerable<FileResult>? files;
        try
        {
            files = await FilePicker.Default.PickMultipleAsync(pickOptions);
        }
        catch (NotImplementedException)
        {
            // Some platforms only expose the single-file picker.
            var single = await FilePicker.Default.PickAsync(pickOptions);
            files = single == null ? null : new[] { single };
        }

        if (files == null)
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

            var contentType = ScreenshotRules.ResolveContentType(file.ContentType, file.FileName);
            if (contentType == null)
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: неподдерживаемый формат");
                continue;
            }

            try
            {
                await using var stream = await file.OpenReadAsync();
                var bytes = await ReadWithLimitAsync(stream, options.MaxFileBytes, cancellationToken);
                result.Add(new ScreenshotAttachment
                {
                    FileName = file.FileName ?? "screenshot",
                    ContentType = contentType,
                    Content = bytes
                });
            }
            catch (InvalidOperationException)
            {
                // Oversized file: skip it, keep the valid ones in the batch.
                rejected.Add($"{file.FileName ?? "screenshot"}: слишком большой файл");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                rejected.Add($"{file.FileName ?? "screenshot"}: не удалось прочитать");
            }
        }

        return new ScreenshotPickResult { Attachments = result, RejectedReasons = rejected };
    }

    private static async Task<byte[]> ReadWithLimitAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var limit = (int)Math.Min(Math.Max(1, maxBytes), int.MaxValue - 1);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken);
            if (read <= 0)
            {
                break;
            }

            total += read;
            if (total > limit)
            {
                throw new InvalidOperationException(
                    "Скриншот слишком большой. Выберите изображение меньшего размера.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }
}
