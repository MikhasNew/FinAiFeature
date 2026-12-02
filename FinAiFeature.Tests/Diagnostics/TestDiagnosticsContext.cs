using System;
using System.IO;
using EfcToXamarinAndroid.Core.Diagnostics;

namespace FinAiFeature.Tests.Diagnostics;

internal sealed class TestStoragePaths : IAppStoragePaths
{
    public TestStoragePaths(string appDataDirectory)
    {
        AppDataDirectory = appDataDirectory;
    }

    public string AppDataDirectory { get; }

    public string Platform => "test";

    public string AppVersion => "1.0.0-test";
}

internal sealed class TestDiagnosticsContext : IDisposable
{
    public TestDiagnosticsContext()
    {
        Root = Path.Combine(Path.GetTempPath(), "finai-diag-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);

        Options = new DiagnosticsOptions
        {
            RootDirectory = Root,
            Enabled = true,
            PrivacyMode = PrivacyMode.Diagnostic
        };

        Paths = new TestStoragePaths(Root);
    }

    public string Root { get; }

    public DiagnosticsOptions Options { get; }

    public IAppStoragePaths Paths { get; }

    /// <summary>Minimal byte sequence with a valid PNG signature, enough for validation tests.</summary>
    public static byte[] CreatePng(int extraBytes = 0)
    {
        var content = new byte[8 + Math.Max(0, extraBytes)];
        content[0] = 0x89;
        content[1] = 0x50;
        content[2] = 0x4E;
        content[3] = 0x47;
        content[4] = 0x0D;
        content[5] = 0x0A;
        content[6] = 0x1A;
        content[7] = 0x0A;
        return content;
    }

    public DiagnosticsService CreateService(PrivacyMode? mode = null)
    {
        if (mode.HasValue)
        {
            Options.PrivacyMode = mode.Value;
        }

        return new DiagnosticsService(Options, Paths);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }
}
