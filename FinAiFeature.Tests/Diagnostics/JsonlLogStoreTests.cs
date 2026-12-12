using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class JsonlLogStoreTests
{
    [Fact]
    public async Task EnqueueAndFlush_WritesReadableJsonlRecord()
    {
        using var context = new TestDiagnosticsContext();
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        store.Enqueue(new LogRecord
        {
            Level = "Error",
            Event = "Test.Failure",
            Message = "Something broke",
            SessionId = "session-1"
        });

        await store.FlushAsync(TimeSpan.FromSeconds(5));

        var records = await store.ReadRecentAsync(10);

        records.Should().ContainSingle();
        records[0].Event.Should().Be("Test.Failure");
        records[0].Message.Should().Be("Something broke");
        records[0].SessionId.Should().Be("session-1");
    }

    [Fact]
    public async Task Rotation_KeepsSeveralSegments()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.MaxLogFileBytes = 400;
        context.Options.MaxLogFiles = 50;
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        for (var i = 0; i < 40; i++)
        {
            store.Enqueue(new LogRecord
            {
                Level = "Information",
                Event = "Rotation.Test",
                Message = new string('x', 120),
                SessionId = "session-1"
            });
        }

        await store.FlushAsync(TimeSpan.FromSeconds(5));

        var files = Directory.GetFiles(context.Options.LogsDirectory, "app-*.jsonl");
        files.Length.Should().BeGreaterThan(1);

        var records = await store.ReadRecentAsync(100);
        records.Count.Should().Be(40);
    }

    [Fact]
    public async Task WriteCriticalAsync_CreatesCrashFile()
    {
        using var context = new TestDiagnosticsContext();
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        await store.WriteCriticalAsync(new LogRecord
        {
            Level = "Fatal",
            Event = "App.Crashed",
            Message = "Unhandled",
            SessionId = "session-2"
        });

        var crashes = await store.ReadCrashesAsync(10);

        crashes.Should().ContainSingle();
        crashes[0].Level.Should().Be("Fatal");
        Directory.GetFiles(context.Options.LogsDirectory, "crash-*.json").Should().ContainSingle();
    }

    [Fact]
    public async Task WriteCriticalAsync_CrashFilesCappedAtMaxCrashFiles()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.MaxCrashFiles = 3;
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        for (var i = 0; i < 6; i++)
        {
            await store.WriteCriticalAsync(new LogRecord
            {
                Level = "Fatal",
                Event = "App.Crashed",
                Message = "crash " + i,
                SessionId = "session-cap"
            });
        }

        Directory.GetFiles(context.Options.LogsDirectory, "crash-*.json")
            .Should().HaveCount(3, "crash files are capped (tier-3 retention)");
    }

    [Fact]
    public async Task ClearAsync_RemovesLogFiles()
    {
        using var context = new TestDiagnosticsContext();
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        store.Enqueue(new LogRecord { Level = "Information", Event = "Before.Clear", Message = "x" });
        await store.FlushAsync(TimeSpan.FromSeconds(5));

        Directory.GetFiles(context.Options.LogsDirectory, "app-*.jsonl").Should().NotBeEmpty();

        await store.ClearAsync();

        Directory.GetFiles(context.Options.LogsDirectory, "app-*.jsonl").Should().BeEmpty();
    }

    [Fact]
    public async Task Overflow_FlushDoesNotBurnFullTimeout()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.LogChannelCapacity = 2;
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        for (var i = 0; i < 60; i++)
        {
            store.Enqueue(new LogRecord { Level = "Information", Event = "Overflow.Test", Message = "x" + i });
        }

        var started = System.Diagnostics.Stopwatch.StartNew();
        await store.FlushAsync(TimeSpan.FromSeconds(4));
        started.Stop();

        started.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        var records = await store.ReadRecentAsync(500);
        records.Count.Should().BeGreaterThan(0);
        records.Count.Should().BeLessThanOrEqualTo(60);
    }

    [Fact]
    public async Task DisabledOptions_DropRecords()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.Enabled = false;
        await using var store = new JsonlLogStore(context.Options, new Redactor(context.Options.PrivacyMode));

        store.Enqueue(new LogRecord { Level = "Information", Event = "Dropped", Message = "x" });
        await store.FlushAsync(TimeSpan.FromSeconds(2));

        (await store.ReadRecentAsync(10)).Should().BeEmpty();
    }
}
