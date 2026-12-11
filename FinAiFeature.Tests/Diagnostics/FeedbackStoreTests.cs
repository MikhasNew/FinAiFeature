using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class FeedbackStoreTests
{
    [Fact]
    public async Task AppendAndRead_RoundTripsRecord()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord
        {
            Type = "bug",
            Rating = 4,
            Message = "Кнопка не работает",
            Expected = "Должна работать",
            Screen = "/settings"
        };

        await store.AppendAsync(record);

        var records = await store.ReadAllAsync();

        records.Should().ContainSingle();
        records[0].Id.Should().Be(record.Id);
        records[0].Message.Should().Be("Кнопка не работает");
        records[0].Rating.Should().Be(4);
    }

    [Fact]
    public async Task ReadAll_SkipsMalformedLines()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        await store.AppendAsync(new FeedbackRecord { Message = "valid one" });

        await System.IO.File.AppendAllTextAsync(store.FilePath, "not-json\n");
        await store.AppendAsync(new FeedbackRecord { Message = "valid two" });

        var records = await store.ReadAllAsync();

        records.Should().HaveCount(2);
        records.Should().OnlyContain(record => record.Message.StartsWith("valid"));
    }

    [Fact]
    public async Task SaveAttachment_IsReadable()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord { Message = "with diagnostics" };

        var relative = await store.SaveAttachmentAsync(record, "{\"schema\":1}", "{\"level\":\"Error\"}");
        record.AttachmentPath = relative;

        relative.Should().Be($"attachments/{record.Id}");
        (await store.ReadAttachmentAsync(record, "context.json")).Should().Be("{\"schema\":1}");
        (await store.ReadAttachmentAsync(record, "logs.jsonl")).Should().Be("{\"level\":\"Error\"}");
        store.ListAttachmentFiles(record).Should().HaveCount(2);
    }

    [Fact]
    public async Task SaveScreenshots_WritesFilesAndMetadata()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord { Message = "with screenshot" };
        record.AttachmentPath = $"attachments/{record.Id}";
        var content = TestDiagnosticsContext.CreatePng(extraBytes: 32);

        var saved = await store.SaveScreenshotsAsync(
            record,
            new List<ScreenshotAttachment>
            {
                new()
                {
                    FileName = "IMG_0001.png",
                    ContentType = "image/png",
                    Content = content
                }
            });

        saved.Should().ContainSingle();
        saved[0].FileName.Should().Be("screenshot-1.png");
        saved[0].ContentType.Should().Be("image/png");
        saved[0].SizeBytes.Should().Be(content.LongLength);

        var read = await store.ReadScreenshotAsync(record, saved[0]);
        read.Should().Equal(content);
    }

    [Fact]
    public async Task ReadScreenshot_RejectsPathTraversal()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord { Message = "safe" };
        record.AttachmentPath = $"attachments/{record.Id}";
        await store.SaveScreenshotsAsync(
            record,
            new List<ScreenshotAttachment>
            {
                new()
                {
                    FileName = "screen.png",
                    ContentType = "image/png",
                    Content = TestDiagnosticsContext.CreatePng()
                }
            });

        var result = await store.ReadScreenshotAsync(
            record,
            new FeedbackScreenshot { FileName = "../../feedback.jsonl" });

        result.Should().BeNull();
    }

    [Fact]
    public async Task AttachmentPathTraversal_IsRejected()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord { Message = "evil", AttachmentPath = "../../feedback.jsonl" };

        store.GetAttachmentDirectory(record).Should().BeNull();
        (await store.ReadAttachmentAsync(record, "context.json")).Should().BeNull();
    }

    [Fact]
    public async Task ClearAsync_RemovesRecordsAndAttachments()
    {
        using var context = new TestDiagnosticsContext();
        var store = new FeedbackStore(context.Options);
        var record = new FeedbackRecord { Message = "to delete" };
        record.AttachmentPath = await store.SaveAttachmentAsync(record, "{}", null);
        await store.AppendAsync(record);

        await store.ClearAsync();

        (await store.ReadAllAsync()).Should().BeEmpty();
        System.IO.Directory.Exists(System.IO.Path.Combine(context.Options.FeedbackDirectory, "attachments"))
            .Should().BeFalse();
    }
}
