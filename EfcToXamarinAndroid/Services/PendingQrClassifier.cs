using System;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Services
{
    public enum PendingQrKind { Unknown, Url, Fns, Hex }

    /// <summary>Classifies a persisted pending QR payload for retry dispatch (W2-12).</summary>
    public static class PendingQrClassifier
    {
        public static PendingQrKind Classify(string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return PendingQrKind.Unknown;
            var trimmed = code.Trim();

            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                return PendingQrKind.Url;

            if (Regex.IsMatch(trimmed, @"^[0-9A-Fa-f]{24}$"))
                return PendingQrKind.Hex;

            // FNS fiscal string: t=...&s=...&fn=...
            if (trimmed.Contains("t=") && trimmed.Contains("s="))
                return PendingQrKind.Fns;

            return PendingQrKind.Unknown;
        }
    }

    public interface IRetryMergeTarget
    {
        string? Description { get; set; }
        decimal Sum { get; set; }
    }

    /// <summary>
    /// Retry merge policy (W2-12): a fetched receipt only overwrites non-empty
    /// user data. ShopName is a fallback for an EMPTY description only;
    /// a zero receipt total never overwrites a real sum.
    /// </summary>
    public static class RetryReceiptMerger
    {
        public static void Apply(IRetryMergeTarget target, Receipt receipt)
        {
            if (target == null || receipt == null) return;

            if (receipt.TotalSum > 0)
                target.Sum = receipt.TotalSum;

            if (!string.IsNullOrWhiteSpace(receipt.Subject))
                target.Description = receipt.Subject;
            else if (string.IsNullOrWhiteSpace(target.Description) && !string.IsNullOrWhiteSpace(receipt.ShopName))
                target.Description = receipt.ShopName;
        }
    }
}
