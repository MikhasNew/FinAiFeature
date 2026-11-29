using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Host-specific way to hand an exported diagnostics archive to the user
    /// (share sheet on MAUI, browser download on the web host).
    /// </summary>
    public interface IDiagnosticsFileSharer
    {
        Task ShareAsync(string filePath, string title);
    }

    /// <summary>
    /// Fallback used by hosts that do not have a share sheet.
    /// </summary>
    public sealed class NoOpDiagnosticsFileSharer : IDiagnosticsFileSharer
    {
        public Task ShareAsync(string filePath, string title) => Task.CompletedTask;
    }
}
