using System.Net;
using System.Text;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Services;
using FluentAssertions;
using MimeKit;
using Xunit;

namespace FinAiFeature.Tests;

public class EmailQrWave2Tests
{
    private static ReceiptParser GenericParser() => new(new List<ReceiptConfiguration>
    {
        new()
        {
            SenderEmail = "*",
            ParseRegex = new ReceiptParseRegex
            {
                ShopName = "Magazin ([^\\n]+)",
                TotalSum = @"Summa[^0-9]*([0-9][0-9 \u00A0.,]*)",
                ReceiptDate = @"Data:\s*(\d{2}\.\d{2}\.\d{4} \d{2}:\d{2})"
            }
        }
    });

    // ---- W2-8 HTML strip ----

    [Fact]
    public void StripHtml_RemovesTagsDecodesEntities()
    {
        var html = "<p>Magazin TEST<br>Summa&nbsp;vsego: <b>150,50</b> BYN<br>Data: 12.10.2025 14:32</p>";
        var text = EmailTextExtractor.StripHtml(html);
        text.Should().Contain("150,50");
        text.Should().NotContain("<b>");
        text.Should().NotContain("&nbsp;");
        text.Should().Contain("Magazin TEST");
    }

    [Fact]
    public async Task ExtractReceiptsFromHtmlMessage_ParsesTotal()
    {
        var config = new AppConfiguration();
        var service = new EmailService(config, GenericParser(), null!, new ReceiptProcessor());
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("shop", "shop@example.by"));
        message.Body = new TextPart("html") { Text = "<p>Magazin TEST<br>Summa&nbsp;vsego: <b>150,50</b> BYN<br>Data: 12.10.2025 14:32</p>" };

        var receipts = await service.ExtractReceiptsFromMessageAsync(message);

        receipts.Should().ContainSingle();
        receipts[0].TotalSum.Should().Be(150.50m);
    }

    [Fact]
    public void SelectBestReceipt_LargerPdfTotalWinsOverTruncatedBody()
    {
        var body = new Receipt { TotalSum = 150m };
        var pdf = new Receipt { TotalSum = 150.50m };
        EmailService.SelectBestReceipt(body, new[] { pdf }).Should().BeSameAs(pdf);
        EmailService.SelectBestReceipt(pdf, new[] { body }).Should().BeSameAs(pdf);
        EmailService.SelectBestReceipt(null, new[] { body }).Should().BeSameAs(body);
    }

    // ---- W2-9 resilience ----

    [Fact]
    public async Task CorruptPdfAttachment_DoesNotKillBodyReceipt()
    {
        var config = new AppConfiguration();
        var service = new EmailService(config, GenericParser(), null!, new ReceiptProcessor());
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("shop", "shop@example.by"));
        var textBody = "Magazin TEST\nSumma vsego: 150,50 BYN\nData: 12.10.2025 14:32";
        var part = new MimePart("application", "pdf") { FileName = "broken.pdf" };
        part.Content = new MimeContent(new MemoryStream(Encoding.UTF8.GetBytes("not a pdf at all")));
        message.Body = new Multipart("mixed") { new TextPart("plain") { Text = textBody }, part };

        var receipts = await service.ExtractReceiptsFromMessageAsync(message);

        receipts.Should().ContainSingle();
        receipts[0].TotalSum.Should().Be(150.50m);
        service.LastFetchFailures.Should().NotBeEmpty("corrupt PDF failure must be reported, not swallowed silently");
    }

    // ---- W2-1/W2-10 fingerprint + watermark ----

    [Fact]
    public void ProcessedStore_RemembersAcrossInstances_AndSelectsOldestFirst()
    {
        var path = Path.Combine(Path.GetTempPath(), $"finai-mail-{Guid.NewGuid():N}.txt");
        try
        {
            var store = new ProcessedEmailStore(path);
            var uids = Enumerable.Range(1, 25).Select(i => (uint)i).ToList();

            var firstWave = store.SelectUidsToProcess(777u, uids);
            firstWave.Should().HaveCount(25, "no silent Take(20) cap");
            firstWave.Should().BeInAscendingOrder();

            foreach (var uid in firstWave.Take(20)) store.MarkProcessed(777u, uid);

            var restarted = new ProcessedEmailStore(path);
            var secondWave = restarted.SelectUidsToProcess(777u, uids);
            secondWave.Should().Equal(21u, 22u, 23u, 24u, 25u);

            // UIDVALIDITY change: fingerprints reset, everything is new again.
            var reset = restarted.SelectUidsToProcess(888u, uids);
            reset.Should().HaveCount(25);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    // ---- W2-11 matcher ----

    private static DataItem Tx(int id, OperacionTyps type, decimal sum, DateTime date, Receipt? receipt = null)
        => new(type, date) { Id = id, Sum = sum, Receipt = receipt };

    [Fact]
    public void Matcher_ClosestInTimeWins()
    {
        var receipt = new Receipt { TotalSum = 100m, ReceiptDate = new DateTime(2026, 1, 15, 10, 5, 0), Currency = "BYN" };
        var near = Tx(1, OperacionTyps.OPLATA, 100m, new DateTime(2026, 1, 15, 10, 0, 0));
        var far = Tx(2, OperacionTyps.OPLATA, 100m, new DateTime(2026, 1, 15, 9, 0, 0));
        var result = ReceiptMatcher.SelectBestMatch(receipt, new[] { far, near });
        result.Confidence.Should().Be(MatchConfidence.High);
        result.Match.Should().BeSameAs(near);
    }

    [Fact]
    public void Matcher_DepositNeverReceivesExpenseReceipt()
    {
        var receipt = new Receipt { TotalSum = 100m, ReceiptDate = new DateTime(2026, 1, 15, 10, 5, 0), Currency = "BYN" };
        var deposit = Tx(1, OperacionTyps.ZACHISLENIE, 100m, new DateTime(2026, 1, 15, 10, 0, 0));
        var result = ReceiptMatcher.SelectBestMatch(receipt, new[] { deposit });
        result.Match.Should().BeNull();
    }

    [Fact]
    public void Matcher_AmbiguousCandidates_NotAutoAttached()
    {
        var receipt = new Receipt { TotalSum = 100m, ReceiptDate = new DateTime(2026, 1, 15, 10, 0, 0), Currency = "BYN" };
        var a = Tx(1, OperacionTyps.OPLATA, 100m, new DateTime(2026, 1, 15, 9, 30, 0));
        var b = Tx(2, OperacionTyps.OPLATA, 100m, new DateTime(2026, 1, 15, 10, 30, 0));
        var result = ReceiptMatcher.SelectBestMatch(receipt, new[] { a, b });
        result.Confidence.Should().Be(MatchConfidence.Ambiguous);
        result.Match.Should().BeNull();
    }

    [Fact]
    public void Matcher_DatelessReceipt_Quarantined()
    {
        var receipt = new Receipt { TotalSum = 100m, ReceiptDate = default, Currency = "BYN" };
        var a = Tx(1, OperacionTyps.OPLATA, 100m, new DateTime(2026, 1, 15, 10, 0, 0));
        var result = ReceiptMatcher.SelectBestMatch(receipt, new[] { a });
        result.Match.Should().BeNull();
        result.Confidence.Should().Be(MatchConfidence.None);
    }

    // ---- W2-12 FNS variants ----

    [Theory]
    [InlineData("t=20251012T1432&s=173,00&fn=1234567890&i=4567&fp=987654321&n=1")]
    [InlineData("t=20251012T143205&s=173.00&fn=1234567890&i=4567&fp=987654321&n=1")]
    public void FnsParser_Variants_ExtractDateSumFnFdFp(string raw)
    {
        var data = FnsQrParser.Parse(raw);
        data.Sum.Should().Be(173.00m);
        data.Date.Should().NotBeNull();
        data.Fn.Should().Be("1234567890");
        data.Fd.Should().Be("4567");
        data.Fp.Should().Be("987654321");
    }

    [Fact]
    public void PendingQrClassifier_CoversUrlFnsHex()
    {
        PendingQrClassifier.Classify("https://ikassa.example/r/ABC?x=1").Should().Be(PendingQrKind.Url);
        PendingQrClassifier.Classify("t=20251012T1432&s=173,00&fn=123&i=1&fp=2&n=1").Should().Be(PendingQrKind.Fns);
        PendingQrClassifier.Classify("0123456789abcdef01234567").Should().Be(PendingQrKind.Hex);
    }

    // ---- W2-12 retry preservation ----

    [Fact]
    public void RetryMerge_PreservesExistingDescriptionAndSumWhenReceiptMissingFields()
    {
        var item = new FinanceItemForTest { Description = "My shop", Sum = 42m };
        var receipt = new Receipt { TotalSum = 0m, Subject = null, ShopName = "OTHER" };
        RetryReceiptMerger.Apply(item, receipt);
        item.Description.Should().Be("My shop", "ShopName only fills an EMPTY description");
        item.Sum.Should().Be(42m, "zero receipt total must not overwrite a real sum");

        var empty = new FinanceItemForTest { Description = null, Sum = 0m };
        var receipt2 = new Receipt { TotalSum = 99m, Subject = null, ShopName = "FALLBACK SHOP" };
        RetryReceiptMerger.Apply(empty, receipt2);
        empty.Description.Should().Be("FALLBACK SHOP");
        empty.Sum.Should().Be(99m);
    }

    private sealed class FinanceItemForTest : IRetryMergeTarget
    {
        public string? Description { get; set; }
        public decimal Sum { get; set; }
    }

    // ---- W2-12 QR typed errors ----

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        public FakeHandler(HttpStatusCode status, string body) { _status = status; _body = body; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
    }

    [Fact]
    public async Task QrDetailed_Http500_ReturnsTypedErrorNotNullSuccess()
    {
        var config = new AppConfiguration();
        var service = new QrCodeService(config, GenericParser(), new HttpClient(new FakeHandler(HttpStatusCode.InternalServerError, "boom")));
        var result = await service.GetReceiptByUrlDetailedAsync("https://ikassa.example/receipt/ABC");
        result.Receipt.Should().BeNull();
        result.Error.Should().Be(QrErrorKind.Http);
    }

    [Fact]
    public async Task QrDetailed_ZeroTotal_IsNotSuccess()
    {
        var config = new AppConfiguration
        {
            ReceiptConfigurations = new List<ReceiptConfiguration>
            {
                new()
                {
                    Name = "zero", IsActive = true, UrlPattern = "zero\\.example",
                    ParseRegex = new ReceiptParseRegex { TotalSum = @"Summa[^0-9]*([0-9][0-9.,]*)" }
                }
            }
        };
        var parserForZero = new ReceiptParser(config.ReceiptConfigurations);
        var service = new QrCodeService(config, parserForZero, new HttpClient(new FakeHandler(HttpStatusCode.OK, "Summa: 0,00 BYN")));
        var result = await service.GetReceiptByUrlDetailedAsync("https://zero.example/r/1");
        result.Error.Should().Be(QrErrorKind.ZeroTotal);
    }
}
