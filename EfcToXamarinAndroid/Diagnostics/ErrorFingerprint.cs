using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Diagnostics
{
    /// <summary>
    /// Builds a stable, low-cardinality identifier for an exception so that repeated
    /// failures collapse into one group during analysis.
    /// </summary>
    public static class ErrorFingerprint
    {
        private static readonly Regex MethodRegex = new(
            @"^\s*at\s+(?<method>[^(]+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string Compute(Exception exception)
        {
            if (exception == null)
            {
                throw new ArgumentNullException(nameof(exception));
            }

            var type = exception.GetType().FullName ?? exception.GetType().Name;
            var method = ExtractTopMethod(exception);
            var inner = exception.InnerException?.GetType().FullName ?? string.Empty;
            var raw = $"{type}|{method}|{inner}";

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash).Substring(0, 12).ToLowerInvariant();
        }

        public static string Compute(ExceptionInfo exception)
        {
            if (exception == null)
            {
                throw new ArgumentNullException(nameof(exception));
            }

            var method = exception.Stack?.FirstOrDefault() ?? string.Empty;
            var inner = exception.Inner?.Type ?? string.Empty;
            var raw = $"{exception.Type}|{method}|{inner}";
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash).Substring(0, 12).ToLowerInvariant();
        }

        private static string ExtractTopMethod(Exception exception)
        {
            var stack = exception.StackTrace;
            if (!string.IsNullOrWhiteSpace(stack))
            {
                foreach (var line in stack.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var match = MethodRegex.Match(line);
                    if (match.Success)
                    {
                        return match.Groups["method"].Value.Trim();
                    }
                }
            }

            return exception.TargetSite?.Name ?? "unknown";
        }
    }
}
