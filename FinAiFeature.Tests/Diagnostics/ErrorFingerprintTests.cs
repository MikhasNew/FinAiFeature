using System;
using System.Collections.Generic;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class ErrorFingerprintTests
{
    [Fact]
    public void Compute_IsStableForSameExceptionShape()
    {
        var first = CaptureException();
        var second = CaptureException();

        ErrorFingerprint.Compute(first).Should().Be(ErrorFingerprint.Compute(second));
    }

    [Fact]
    public void Compute_DiffersForDifferentExceptionTypes()
    {
        var invalid = new InvalidOperationException("boom");
        var argument = new ArgumentException("boom");

        ErrorFingerprint.Compute(invalid).Should().NotBe(ErrorFingerprint.Compute(argument));
    }

    [Fact]
    public void Compute_FromExceptionInfo_UsesTopStackFrame()
    {
        var info = new ExceptionInfo
        {
            Type = "System.InvalidOperationException",
            Message = "boom",
            Stack = new List<string> { "MyApp.Service.Run()", "MyApp.Page.Load()" }
        };

        var same = new ExceptionInfo
        {
            Type = "System.InvalidOperationException",
            Message = "different message",
            Stack = new List<string> { "MyApp.Service.Run()", "MyApp.Page.Load()" }
        };

        var different = new ExceptionInfo
        {
            Type = "System.InvalidOperationException",
            Message = "boom",
            Stack = new List<string> { "MyApp.Other.Run()" }
        };

        ErrorFingerprint.Compute(info).Should().Be(ErrorFingerprint.Compute(same));
        ErrorFingerprint.Compute(info).Should().NotBe(ErrorFingerprint.Compute(different));
    }

    [Fact]
    public void Compute_ReturnsShortLowercaseHash()
    {
        var fingerprint = ErrorFingerprint.Compute(new Exception("x"));

        fingerprint.Should().HaveLength(12);
        fingerprint.Should().MatchRegex("^[0-9a-f]{12}$");
    }

    private static Exception CaptureException()
    {
        try
        {
            throw new InvalidOperationException("same failure");
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
