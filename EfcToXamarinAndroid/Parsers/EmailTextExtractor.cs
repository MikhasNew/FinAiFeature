using System.Net;
using System.Text.RegularExpressions;

namespace EfcToXamarinAndroid.Core.Parsers
{
    /// <summary>HTML → plain text for regex receipt parsing (W2-8).</summary>
    public static class EmailTextExtractor
    {
        public static string StripHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html)) return string.Empty;

            var text = html;
            text = Regex.Replace(text, @"(?i)<br\s*/?>|</p>|</div>|</tr>|</li>", "\n");
            text = Regex.Replace(text, @"(?i)<script[\s\S]*?</script>|<style[\s\S]*?</style>", " ");
            text = Regex.Replace(text, @"<[^>]+>", " ");
            text = WebUtility.HtmlDecode(text);
            text = text.Replace('\u00A0', ' ').Replace('\u202F', ' ');
            text = Regex.Replace(text, @"[ \t]+", " ");
            text = Regex.Replace(text, @"\n\s*\n+", "\n");
            return text.Trim();
        }
    }
}
