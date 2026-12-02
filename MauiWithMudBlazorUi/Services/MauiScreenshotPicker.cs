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
        options ??= new ScreenshotPickOptions();
        if (options.MaxCount <= 0)
        {
            return Array.Empty<ScreenshotAttachment>();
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
            return Array.Empty<ScreenshotAttachment>();
        }

        var result = new List<ScreenshotAttachment>();
        foreach (var file in files)
        {
            if (result.Count >= options.MaxCount || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var contentType = ScreenshotRules.ResolveContentType(file.ContentType, file.FileName);
            if (contentType == null)
            {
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
                // The file is larger than the configured limit; surface it to the user.
                throw;
            }
            catch
            {
                // Skip files that disappeared or could not be read; keep the rest.
            }
        }

        return result;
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
