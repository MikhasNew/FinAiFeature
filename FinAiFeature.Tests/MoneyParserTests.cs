using System.Globalization;
using EfcToXamarinAndroid.Core.Parsers;
using Xunit;

namespace FinAiFeature.Tests;

public class MoneyParserTests
{
    public static IEnumerable<object[]> Corpus()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "TestData", "Money", "amounts.tsv");
        // When run from bin, resolve relative to source tree via entry assembly location fallback search.
        var candidates = new[]
        {
            Path.GetFullPath(path),
            Path.Combine(Directory.GetCurrentDirectory(), "TestData", "Money", "amounts.tsv"),
        };
        var file = Array.Find(candidates, File.Exists);
        if (file == null)
        {
            // Search upward from current directory for FinAiFeature.Tests/TestData.
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && file == null)
            {
                var c = Path.Combine(dir.FullName, "FinAiFeature.Tests", "TestData", "Money", "amounts.tsv");
                if (File.Exists(c)) file = c;
                var c2 = Path.Combine(dir.FullName, "TestData", "Money", "amounts.tsv");
                if (File.Exists(c2)) file = c2;
                dir = dir.Parent;
            }
        }
        Assert.NotNull(file);
        foreach (var line in File.ReadAllLines(file!))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            yield return new object[] { parts[0], parts[1] };
        }
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void TryParse_CorpusAmount_ReturnsExpected(string input, string expectedText)
    {
        var expected = decimal.Parse(expectedText, CultureInfo.InvariantCulture);
        Assert.True(MoneyParser.TryParse(input, out var actual), $"Failed to parse '{input}'");
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("ru-RU")]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void TryParse_IsCultureIndependent(string culture)
    {
        var prev = Thread.CurrentThread.CurrentCulture;
        var prevUi = Thread.CurrentThread.CurrentUICulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
            Thread.CurrentThread.CurrentUICulture = new CultureInfo(culture);
            Assert.True(MoneyParser.TryParse("1 500,50", out var a));
            Assert.Equal(1500.50m, a);
            Assert.True(MoneyParser.TryParse("1.500,00", out var b));
            Assert.Equal(1500.00m, b);
            Assert.True(MoneyParser.TryParse("150.50", out var c));
            Assert.Equal(150.50m, c);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = prev;
            Thread.CurrentThread.CurrentUICulture = prevUi;
        }
    }

    [Theory]
    [InlineData("-150,50", -150.50)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData(null, 0)]
    public void TryParse_NegativeAndInvalid(string? input, double expected)
    {
        var ok = MoneyParser.TryParse(input, out var actual);
        if (string.IsNullOrEmpty(input) || input == "abc")
        {
            Assert.False(ok);
            Assert.Equal(0m, actual);
        }
        else
        {
            Assert.True(ok);
            Assert.Equal((decimal)expected, actual);
        }
    }
}
