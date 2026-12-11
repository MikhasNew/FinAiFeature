using Xunit;

namespace FinAiFeature.Tests;

/// <summary>
/// Fact that is skipped when a local-only real test-data file is absent.
/// Root: env FINAI_TESTDATA_LOCAL, default C:\Users\admin\FinAiTestData.
/// </summary>
public sealed class LocalDataFactAttribute : FactAttribute
{
    public LocalDataFactAttribute(string relativePath)
    {
        var root = Environment.GetEnvironmentVariable("FINAI_TESTDATA_LOCAL")
            ?? @"C:\Users\admin\FinAiTestData";
        if (!File.Exists(Path.Combine(root, relativePath)))
            Skip = $"Local test data absent: {relativePath}";
    }

    public static string Root =>
        Environment.GetEnvironmentVariable("FINAI_TESTDATA_LOCAL") ?? @"C:\Users\admin\FinAiTestData";

    public static string PathOf(string relativePath) => Path.Combine(Root, relativePath);
}
