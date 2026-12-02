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
