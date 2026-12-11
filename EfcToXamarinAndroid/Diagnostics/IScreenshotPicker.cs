using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Host-specific way to let the user pick screenshots from the device.
    /// Implementations must return raw image bytes; the diagnostics service
    /// validates and stores them.
    /// </summary>
    public interface IScreenshotPicker
    {
        Task<IReadOnlyList<ScreenshotAttachment>> PickAsync(
            ScreenshotPickOptions options,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Picks images and reports per-file rejections (oversized, unreadable, …)
        /// instead of discarding the whole batch. Default implementation keeps the
        /// original contract for hosts that do not override it.
        /// </summary>
        async Task<ScreenshotPickResult> PickWithReportAsync(
            ScreenshotPickOptions options,
            CancellationToken cancellationToken = default)
        {
            var attachments = await PickAsync(options, cancellationToken).ConfigureAwait(false);
            return new ScreenshotPickResult
            {
                Attachments = attachments ?? Array.Empty<ScreenshotAttachment>(),
                RejectedReasons = Array.Empty<string>()
            };
        }
    }

    /// <summary>Picked attachments plus human-readable reasons for skipped files.</summary>
    public sealed class ScreenshotPickResult
    {
        public IReadOnlyList<ScreenshotAttachment> Attachments { get; init; } = Array.Empty<ScreenshotAttachment>();

        public IReadOnlyList<string> RejectedReasons { get; init; } = Array.Empty<string>();
    }

    /// <summary>Fallback for hosts that cannot pick images.</summary>
    public sealed class UnsupportedScreenshotPicker : IScreenshotPicker
    {
        public Task<IReadOnlyList<ScreenshotAttachment>> PickAsync(
            ScreenshotPickOptions options,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ScreenshotAttachment>>(Array.Empty<ScreenshotAttachment>());
    }
}
