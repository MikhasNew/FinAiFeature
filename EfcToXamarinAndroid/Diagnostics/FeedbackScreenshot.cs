using System;
using System.Collections.Generic;
using System.IO;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Image bytes selected by the user, before they are persisted next to a
    /// feedback record. Screenshots are stored as-is and are never redacted.
    /// </summary>
    public sealed class ScreenshotAttachment
    {
        public string FileName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public byte[] Content { get; set; } = Array.Empty<byte>();
    }

    /// <summary>
    /// Metadata for one screenshot stored in
    /// <c>feedback/attachments/&lt;id&gt;/screenshots/</c>.
    /// </summary>
    public sealed class FeedbackScreenshot
    {
        /// <summary>Stored file name (for example <c>screenshot-1.png</c>).</summary>
        public string FileName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long SizeBytes { get; set; }
    }

    /// <summary>Limits and labels used by a host-specific screenshot picker.</summary>
    public sealed class ScreenshotPickOptions
    {
        public int MaxCount { get; set; } = 3;

        public long MaxFileBytes { get; set; } = 5 * 1024 * 1024;

        public string Title { get; set; } = "Choose screenshots";
    }

    /// <summary>
    /// Validation shared by the host pickers, the feedback dialog and the
    /// diagnostics service. Only a small set of raster formats is accepted.
    /// </summary>
    public static class ScreenshotRules
    {
        private static readonly Dictionary<string, string> ExtensionByContentType =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["image/png"] = ".png",
                ["image/jpeg"] = ".jpg",
                ["image/webp"] = ".webp",
                ["image/gif"] = ".gif"
            };

        private static readonly Dictionary<string, string> ContentTypeByExtension =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [".png"] = "image/png",
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".webp"] = "image/webp",
                [".gif"] = "image/gif"
            };

        public static string? ResolveContentType(string? contentType, string? fileName)
        {
            var normalized = contentType?.Split(';')[0].Trim().ToLowerInvariant();
            if (string.Equals(normalized, "image/jpg", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "image/jpeg";
            }

            if (!string.IsNullOrEmpty(normalized) && ExtensionByContentType.ContainsKey(normalized))
            {
                return normalized;
            }

            var extension = Path.GetExtension(fileName ?? string.Empty);
            return ContentTypeByExtension.TryGetValue(extension, out var inferred)
                ? inferred
                : null;
        }

        public static string GetExtension(string contentType)
        {
            if (!ExtensionByContentType.TryGetValue(contentType, out var extension))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(contentType),
                    contentType,
                    "Unsupported screenshot content type.");
            }

            return extension;
        }

        public static bool HasValidImageSignature(ReadOnlySpan<byte> content, string contentType) =>
            contentType switch
            {
                "image/png" => content.Length >= 8 &&
                               content[0] == 0x89 &&
                               content[1] == 0x50 &&
                               content[2] == 0x4E &&
                               content[3] == 0x47 &&
                               content[4] == 0x0D &&
                               content[5] == 0x0A &&
                               content[6] == 0x1A &&
                               content[7] == 0x0A,
                "image/jpeg" => content.Length >= 3 &&
                                content[0] == 0xFF &&
                                content[1] == 0xD8 &&
                                content[2] == 0xFF,
                "image/gif" => content.Length >= 6 &&
                               (MatchesAscii(content, 0, "GIF87a") || MatchesAscii(content, 0, "GIF89a")),
                "image/webp" => content.Length >= 12 &&
                                MatchesAscii(content, 0, "RIFF") &&
                                MatchesAscii(content, 8, "WEBP"),
                _ => false
            };

        private static bool MatchesAscii(ReadOnlySpan<byte> content, int offset, string value)
        {
            if (content.Length < offset + value.Length)
            {
                return false;
            }

            for (var i = 0; i < value.Length; i++)
            {
                if (content[offset + i] != value[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
