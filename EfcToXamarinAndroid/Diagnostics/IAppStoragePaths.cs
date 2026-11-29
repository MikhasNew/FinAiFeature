namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Host-specific information used to enrich diagnostics records.
    /// </summary>
    public interface IAppStoragePaths
    {
        /// <summary>Private application data folder (writable on every platform).</summary>
        string AppDataDirectory { get; }

        /// <summary>Short platform name, for example "android", "windows", "web".</summary>
        string Platform { get; }

        /// <summary>Human readable application version.</summary>
        string AppVersion { get; }
    }
}
