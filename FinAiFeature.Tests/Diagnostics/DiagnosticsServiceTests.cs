using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class DiagnosticsServiceTests
{
    [Fact]
    public async Task SubmitFeedback_RequiresConsent()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        var act = () => service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "text",
            Consent = false
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SubmitFeedback_RedactsUserTextAndSavesAttachment()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        service.SetScreen("/settings");
        service.Breadcrumb("tap.feedback");

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Type = "bug",
            Rating = 5,
            Message = "Не работает для user@example.com, телефон +7 999 123 45 67",
            Expected = "Должно работать",
            Contact = "user@example.com",
            Consent = true,
            AttachDiagnostics = true,
            Context = new Dictionary<string, object?>
            {
                ["password"] = "secret",
                ["amount"] = 100m
            }
        });

        record.Message.Should().NotContain("user@example.com");
        record.Message.Should().NotContain("+7 999 123 45 67");
        record.Contact.Should().Be(Redactor.Placeholder);
        record.Context!["password"].Should().Be(Redactor.Placeholder);
        record.Context["amount"].Should().Be(100m);
        record.AttachmentPath.Should().NotBeNullOrEmpty();

        var attachment = await service.GetFeedbackAttachmentAsync(record);
        attachment.Should().NotBeNullOrEmpty();
        File.Exists(Path.Combine(context.Options.FeedbackDirectory,
            record.AttachmentPath!.Replace('/', Path.DirectorySeparatorChar), "context.json"))
            .Should().BeTrue();

        (await service.GetFeedbackAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task SubmitFeedback_RedactsScreenAndBreadcrumbDataInAttachment()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService(PrivacyMode.Strict);
        service.SetScreen("/settings?access_token=test-token&user=user@example.com");
        service.Breadcrumb("settings.open", new Dictionary<string, object?>
        {
            ["email"] = "user@example.com",
            ["amount"] = 123m,
            ["note"] = "token=test-token"
        });

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "Synthetic privacy regression case",
            Consent = true,
            AttachDiagnostics = true
        });

        var attachment = await service.GetFeedbackAttachmentAsync(record);

        record.Screen.Should().NotContain("user@example.com");
        record.Screen.Should().NotContain("test-token");
        attachment.Should().NotContain("user@example.com");
        attachment.Should().NotContain("test-token");
        attachment.Should().Contain($"\"amount\": \"{Redactor.Placeholder}\"");
    }

    [Fact]
    public async Task SubmitFeedback_SavesScreenshotsWithoutDiagnostics()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        var content = TestDiagnosticsContext.CreatePng(extraBytes: 64);

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "Кнопка смещена",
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

        record.AttachmentPath.Should().NotBeNullOrEmpty();
        record.Screenshots.Should().ContainSingle();
        record.Screenshots![0].FileName.Should().Be("screenshot-1.png");

        var saved = await service.GetFeedbackScreenshotAsync(record, record.Screenshots[0]);
        saved.Should().Equal(content);

        var storedRecords = await service.GetFeedbackAsync();
        storedRecords.Should().ContainSingle();
        storedRecords[0].Screenshots.Should().ContainSingle();
    }

    [Fact]
    public async Task SubmitFeedback_RejectsTooManyScreenshots()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.MaxFeedbackScreenshots = 1;
        await using var service = context.CreateService();

        var act = () => service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "too many",
            Consent = true,
            Screenshots = new List<ScreenshotAttachment>
            {
                new() { FileName = "a.png", ContentType = "image/png", Content = TestDiagnosticsContext.CreatePng() },
                new() { FileName = "b.png", ContentType = "image/png", Content = TestDiagnosticsContext.CreatePng() }
            }
        });

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SubmitFeedback_RejectsContentThatIsNotAnImage()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        var act = () => service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "fake image",
            Consent = true,
            Screenshots = new List<ScreenshotAttachment>
            {
                new()
                {
                    FileName = "evil.png",
                    ContentType = "image/png",
                    Content = new byte[] { 0x4D, 0x5A, 0x90, 0x00 }
                }
            }
        });

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SubmitFeedback_RejectsOversizedScreenshot()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.MaxScreenshotBytes = 16;
        await using var service = context.CreateService();

        var act = () => service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "big image",
            Consent = true,
            Screenshots = new List<ScreenshotAttachment>
            {
                new()
                {
                    FileName = "big.png",
                    ContentType = "image/png",
                    Content = TestDiagnosticsContext.CreatePng(extraBytes: 64)
                }
            }
        });

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SubmitFeedback_ScreenshotOnly_DoesNotAttachDiagnostics()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        service.SetScreen("/settings");
        service.Breadcrumb("secret.action.before.screenshot");
        service.LogError("Test.Error", new InvalidOperationException("boom-secret"));
        await service.FlushAsync();

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "screenshot only",
            Consent = true,
            AttachDiagnostics = false,
            Screenshots = new List<ScreenshotAttachment>
            {
                new() { FileName = "screen.png", ContentType = "image/png", Content = TestDiagnosticsContext.CreatePng(extraBytes: 16) }
            }
        });

        record.DiagnosticsAttached.Should().BeFalse();
        var attachment = await service.GetFeedbackAttachmentAsync(record);
        attachment.Should().NotBeNullOrEmpty();
        attachment.Should().NotContain("secret.action");
        attachment.Should().NotContain("boom-secret");
        attachment.Should().NotContain("preview");
        attachment.Should().NotContain("breadcrumbs");
        attachment.Should().NotContain("recentErrors");
        attachment.Should().NotContain("recentLogs");
        attachment.Should().Contain("\"screenshotCount\": 1");
    }

    [Fact]
    public async Task Disabled_BreadcrumbAndAttachDiagnostics_AreIgnored()
    {
        using var context = new TestDiagnosticsContext();
        context.Options.Enabled = false;
        await using var service = context.CreateService();
        service.Breadcrumb("should.not.accumulate");

        var preview = await service.BuildAttachmentPreviewAsync();
        preview.BreadcrumbCount.Should().Be(0);

        var record = await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "disabled diagnostics",
            Consent = true,
            AttachDiagnostics = true
        });

        record.DiagnosticsAttached.Should().BeFalse();
        record.AttachmentPath.Should().BeNull();
    }

    [Fact]
    public async Task LogFatal_WritesSingleMainLogRecordAndCrashFile()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        service.LogFatal("Test.Fatal", new InvalidOperationException("fatal-once"));
        await service.FlushAsync();
        // WriteCritical is fire-and-forget from LogFatal; poll briefly for the files.
        for (var i = 0; i < 50; i++)
        {
            var crashes = await service.GetRecentErrorsAsync(10);
            if (Directory.GetFiles(context.Options.LogsDirectory, "crash-*.json").Length > 0 &&
                (await service.GetRecentLogsAsync(10)).Any(r => r.Level == "Fatal"))
            {
                break;
            }

            await Task.Delay(50);
        }

        var logs = await service.GetRecentLogsAsync(50);
        logs.Count(r => r.Level == "Fatal" && r.Event == "Test.Fatal").Should().Be(1);
        Directory.GetFiles(context.Options.LogsDirectory, "crash-*.json").Should().ContainSingle();
    }

    [Fact]
    public async Task BuildAttachmentPreview_CountsRecentDiagnostics()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();
        service.SetScreen("/home");
        service.Breadcrumb("open.page");
        service.LogError("Test.Error", new InvalidOperationException("boom"));
        await service.FlushAsync();

        var preview = await service.BuildAttachmentPreviewAsync();

        preview.Screen.Should().Be("/home");
        preview.Platform.Should().Be("test");
        preview.PrivacyMode.Should().Be("diagnostic");
        preview.RecentErrorCount.Should().BeGreaterThan(0);
        preview.BreadcrumbCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ClearAsync_RemovesLogsAndFeedback()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        service.LogInfo("Test.Info", "hello");
        await service.FlushAsync();
        await service.SubmitFeedbackAsync(new FeedbackDraft
        {
            Message = "feedback",
            Consent = true,
            AttachDiagnostics = false
        });

        await service.ClearAsync();

        (await service.GetFeedbackAsync()).Should().BeEmpty();
        (await service.GetRecentLogsAsync()).Should().NotContain(record => record.Event == "Test.Info");
    }

    [Fact]
    public async Task UpdateSettings_ChangesPrivacyModeAndLimits()
    {
        using var context = new TestDiagnosticsContext();
        await using var service = context.CreateService();

        service.UpdateSettings(new DiagnosticsSettings
        {
            Enabled = true,
            PrivacyMode = "strict",
            MaxLogFiles = 3,
            RetentionDays = 5
        });

        service.Options.PrivacyMode.Should().Be(PrivacyMode.Strict);
        service.Options.MaxLogFiles.Should().Be(3);
        service.Options.RetentionDays.Should().Be(5);
    }
}
