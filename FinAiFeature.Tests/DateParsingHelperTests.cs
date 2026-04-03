using System;
using Xunit;
using EfcToXamarinAndroid.Core.Parsers;

namespace FinAiFeature.Tests
{
    public class DateParsingHelperTests
    {
        [Theory]
        [InlineData("10.02.2026 12:34:56", 2026, 02, 10, 12, 34, 56)]
        [InlineData("10.02.2026", 2026, 02, 10, 0, 0, 0)]
        [InlineData("2026-02-10 12:34", 2026, 02, 10, 12, 34, 0)]
        public void TryParseAnyDate_ValidFormats_ReturnsTrue(string input, int year, int month, int day, int hour, int min, int sec)
        {
            bool success = DateParsingHelper.TryParseAnyDate(input, out DateTime result);
            Assert.True(success);
            Assert.Equal(new DateTime(year, month, day, hour, min, sec), result);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("invalid-date")]
        public void TryParseAnyDate_InvalidFormats_ReturnsFalse(string input)
        {
            bool success = DateParsingHelper.TryParseAnyDate(input, out DateTime result);
            Assert.False(success);
        }
    }
}
