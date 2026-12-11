using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class DiagnosticsExporterTests
{
    [Fact]
    public async Task ExportFeedback_IncludesOnlySelectedReportAndRedactsLegacyAttachment()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        var image = TestDiagnosticsContext.CreatePng(extraBytes: 16);
        var selected = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "Selected synthetic report",
            Expected = "Expected synthetic result",
            Consent = true,
            AttachDiagnostics = true,
            Screenshots = new List<ScreenshotAttachment>
            {
                new() { FileName = "screen.png", ContentType = "image/png", Content = image }
            }
        });
        await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "Different report must stay out",
            Consent = true,
            AttachDiagnostics = false
        });

        var attachmentDirectory = Path.Combine(
            context.Options.FeedbackDirectory,
            selected.AttachmentPath!.Replace('/', Path.DirectorySeparatorChar));
        await File.WriteAllTextAsync(
            Path.Combine(attachmentDirectory, "context.json"),
            "{\"screen\":\"/settings?access_token=legacy-token&email=user@example.com\",\"breadcrumbs\":[{\"data\":{\"amount\":42.5,\"note\":\"Bearer legacy-token\"}}]}");
        service.UpdateSettings(new DiagnosticsSettings
        {
            Enabled = true,
            PrivacyMode = "strict"
        });

        var zipPath = await service.ExportFeedbackAsync(selected.Id);

        using (var archive = ZipFile.OpenRead(zipPath))
        {
            var feedbackJson = await ReadEntryAsync(archive, "feedback.json");
            feedbackJson.Should().Contain("Selected synthetic report");
            feedbackJson.Should().NotContain("Different report must stay out");

            var contextJson = await ReadEntryAsync(
                archive,
                $"attachments/{selected.Id}/context.json");
            contextJson.Should().NotContain("legacy-token");
            contextJson.Should().NotContain("user@example.com");
            contextJson.Should().Contain($"\"amount\": \"{Redactor.Placeholder}\"");

            archive.Entries.Should().NotContain(entry => entry.FullName.EndsWith(".png"));
            archive.Entries.Should().Contain(entry => entry.Name == "README.txt");
        }

        var zipWithScreenshots = await service.ExportFeedbackAsync(selected.Id, includeScreenshots: true);
        using var screenshotArchive = ZipFile.OpenRead(zipWithScreenshots);
        var screenshotEntry = screenshotArchive.Entries.SingleOrDefault(entry =>
            entry.FullName.Replace('\\', '/') ==
            $"attachments/{selected.Id}/screenshots/screenshot-1.png");
        screenshotEntry.Should().NotBeNull();
        await using var stream = screenshotEntry!.Open();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        buffer.ToArray().Should().Equal(image);
    }

    [Fact]
    public async Task Export_IncludesScreenshotsAndManifestCount()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        var content = TestDiagnosticsContext.CreatePng(extraBytes: 128);

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "screenshot export",
            Consent = true,
            AttachDiagnostics = false,
            Screenshots = new List<ScreenshotAttachment>
            {
                new()
                {
                    FileName = "screen.png",
                    ContentType = "image/png",
                    Content = content
                }
            }
        });

        var zipPath = await service.ExportZipAsync();

        File.Exists(zipPath).Should().BeTrue();
        using var archive = ZipFile.OpenRead(zipPath);

        var screenshotEntry = archive.Entries
            .SingleOrDefault(entry => entry.FullName
                .Replace('\\', '/')
                .EndsWith($"/attachments/{record.Id}/screenshots/screenshot-1.png"));
        screenshotEntry.Should().NotBeNull();

        await using (var stream = screenshotEntry!.Open())
        using (var buffer = new MemoryStream())
        {
            await stream.CopyToAsync(buffer);
            buffer.ToArray().Should().Equal(content);
        }

        var manifestEntry = archive.Entries.Single(entry => entry.Name == "manifest.json");
        await using var manifestStream = manifestEntry.Open();
        using var reader = new StreamReader(manifestStream);
        var manifest = await reader.ReadToEndAsync();

        manifest.Should().Contain("\"screenshotFiles\": 1");
        archive.Entries.Should().Contain(entry => entry.Name == "README.md");
    }

    [Fact]
    public async Task Export_ReRedactsLegacyLogsAndReplacesCorruptLines()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        Directory.CreateDirectory(context.Options.LogsDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(context.Options.LogsDirectory, "app-20260101-001.jsonl"),
            "{\"level\":\"Error\",\"event\":\"Legacy\",\"message\":\"token=legacy-secret\",\"context\":{\"amount\":42}}\nnot-json{{{\n");
        service.UpdateSettings(new DiagnosticsSettings { Enabled = true, PrivacyMode = "strict" });

        var zipPath = await service.ExportZipAsync();

        using var archive = ZipFile.OpenRead(zipPath);
        var logEntryText = string.Empty;
        foreach (var entry in archive.Entries.Where(e => e.FullName.Replace('\\', '/').EndsWith("app-20260101-001.jsonl")))
        {
            await using var stream = entry.Open();
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            logEntryText += await reader.ReadToEndAsync();
        }

        logEntryText.Should().NotContain("legacy-secret");
        logEntryText.Should().NotContain("\"amount\": 42");
        logEntryText.Should().Contain(Redactor.Placeholder);

        var manifestEntry = archive.Entries.Single(entry => entry.Name == "manifest.json");
        await using var manifestStream = manifestEntry.Open();
        using var manifestReader = new StreamReader(manifestStream);
        var manifest = await manifestReader.ReadToEndAsync();
        manifest.Should().Contain("\"privacyMode\": \"strict\"");
    }

    private static async Task<string> ReadEntryAsync(ZipArchive archive, string name)
    {
        var entry = archive.Entries.Single(item => item.FullName.Replace('\\', '/') == name);
        await using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}
