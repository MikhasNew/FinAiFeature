using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class DiagnosticsDigestBuilderTests
{
    [Fact]
    public void Build_GroupsErrorsAndIncludesFeedback()
    {
        var fingerprint = "abc123def456";
        var logs = new List<LogRecord>
        {
            new()
            {
                Ts = DateTimeOffset.UtcNow.AddMinutes(-5),
                Level = "Error",
                Event = "Import.Failed",
                Message = "Invalid XML",
                Fingerprint = fingerprint,
                Platform = "android",
                AppVersion = "2.0",
                Exception = new ExceptionInfo
                {
                    Type = "System.Xml.XmlException",
                    Message = "Unexpected token",
                    Stack = new List<string> { "App.Import()", "App.Page.OnClick()" }
                }
            },
            new()
            {
                Ts = DateTimeOffset.UtcNow.AddMinutes(-1),
                Level = "Error",
                Event = "Import.Failed",
                Message = "Invalid XML again",
                Fingerprint = fingerprint,
                Platform = "android",
                AppVersion = "2.0"
            },
            new()
            {
                Ts = DateTimeOffset.UtcNow,
                Level = "Information",
                Event = "App.Started",
                Message = "started"
            }
        };

        var feedback = new List<FeedbackRecord>
        {
            new()
            {
                Type = "bug",
                Message = "Импорт падает",
                PrivacyMode = "diagnostic",
                Screenshots = new List<FeedbackScreenshot>
                {
                    new()
                    {
                        FileName = "screenshot-1.png",
                        ContentType = "image/png",
                        SizeBytes = 128
                    }
                }
            }
        };

        var markdown = DiagnosticsDigestBuilder.Build(logs, feedback);

        markdown.Should().Contain("# FinApp diagnostics digest");
        markdown.Should().Contain("## Error groups");
        markdown.Should().Contain(fingerprint);
        markdown.Should().Contain("2 occurrence(s)");
        markdown.Should().Contain("Импорт падает");
        markdown.Should().Contain("android");
        markdown.Should().Contain("1 screenshot(s)");
        markdown.Should().Contain("screenshot-1.png");
        markdown.Should().Contain("not redacted");
        markdown.Should().NotContain("App.Started");
    }

    [Fact]
    public void Build_WithoutErrors_ProducesEmptyGroupNote()
    {
        var markdown = DiagnosticsDigestBuilder.Build(
            new List<LogRecord>
            {
                new() { Level = "Information", Event = "App.Started", Message = "ok" }
            },
            Array.Empty<FeedbackRecord>());

        markdown.Should().Contain("_No error records._");
    }

    [Fact]
    public void Build_TruncatesToMaxErrorGroups()
    {
        var logs = new List<LogRecord>();
        for (var i = 0; i < 5; i++)
        {
            logs.Add(new LogRecord
            {
                Level = "Error",
                Event = $"Error.{i}",
                Message = "x",
                Fingerprint = $"fp{i}"
            });
        }

        var markdown = DiagnosticsDigestBuilder.Build(logs, Array.Empty<FeedbackRecord>(), maxErrorGroups: 2);

        var groupCount = markdown.Split("### ").Length - 1;
        groupCount.Should().Be(2);
    }

    [Fact]
    public async Task BuildAsync_SingleFeedbackLayout_IncludesFeedbackAndManifestMode()
    {
        var root = Path.Combine(Path.GetTempPath(), "finai-digest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "attachments", "abc123"));
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, "feedback.json"),
                "{\"schema\":1,\"id\":\"abc123\",\"type\":\"bug\",\"message\":\"Single layout feedback\",\"privacyMode\":\"diagnostic\"}");
            await File.WriteAllTextAsync(
                Path.Combine(root, "attachments", "abc123", "logs.jsonl"),
                "{\"level\":\"Error\",\"event\":\"Single.Failed\",\"message\":\"boom\",\"fingerprint\":\"fp-single\"}\n");
            await File.WriteAllTextAsync(
                Path.Combine(root, "manifest.json"),
                "{\"privacyMode\":\"strict\"}");

            var markdown = await DiagnosticsDigestBuilder.BuildAsync(root);

            markdown.Should().Contain("Single layout feedback");
            markdown.Should().Contain("fp-single");
            markdown.Should().Contain("Privacy mode: strict");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task BuildAsync_CorruptSingleFeedback_FailsExplicitly()
    {
        var root = Path.Combine(Path.GetTempPath(), "finai-digest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "feedback.json"), "not-json{{{");

            var act = () => DiagnosticsDigestBuilder.BuildAsync(root);

            await act.Should().ThrowAsync<InvalidDataException>();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task BuildAsync_ZipWithEscapingEntry_IsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), "finai-digest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var zipPath = Path.Combine(root, "evil.zip");
        try
        {
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("../evil.txt");
                await using var stream = entry.Open();
                await stream.WriteAsync(new byte[] { 1, 2, 3 });
            }

            var act = () => DiagnosticsDigestBuilder.BuildAsync(zipPath);

            await act.Should().ThrowAsync<InvalidDataException>();
            File.Exists(Path.Combine(Path.GetTempPath(), "evil.txt")).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
