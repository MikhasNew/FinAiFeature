using System.Text.Json;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinAiFeature.Tests;

public class SmsPipelineWave2Tests
{
    private static BankConfiguration TestBank(string sender = "Test-Bank") => new()
    {
        Name = "Test",
        SmsNumber = sender,
        PaymentTemplates = new[] { "OPLATA", "Spisanie" },
        DepositTemplates = new[] { "ZACHISLENIE", "Popolnenie" },
        CashTemplates = new[] { "NALICHNYE" },
        SmsParseRegex = new SmsParseRegex
        {
            OperacionTyp = "^[A-Za-z]+",
            Sum = @"Summa:\s*(-?[0-9][0-9 \u00A0\u202F.,]*)",
            Karta = "Karta:([0-9]{4})",
            Date = @"(\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}:\d{2})",
            Descripton = "([^\\n]+)",
            Mcc = "MCC:(\\d{4})",
            Balance = "Balance:([ 0-9.,]+)"
        }
    };

    private static Sms MakeSms(string sender, string text, string? epochMs = null)
    {
        var sms = new Sms();
        sms.setAddress(sender);
        sms.setMsg(text);
        if (epochMs != null) sms.setTime(epochMs);
        return sms;
    }

    private static async Task<List<DataItem>> Parse(List<Sms> sms, BankConfiguration? bank = null)
        => await new SmsTransactionParser().ParseAsync(sms, new List<BankConfiguration> { bank ?? TestBank() });

    // ---- W2-3: date fallback ----

    [Fact]
    public async Task NoDateInText_FallsBackToSmsTimeEpoch()
    {
        var epochMs = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var sms = MakeSms("Test-Bank", "OPLATA Summa: 300,00 BYN Karta:1234", epochMs.ToString());
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].Date.Should().BeCloseTo(
            DateTimeOffset.FromUnixTimeMilliseconds(epochMs).LocalDateTime, TimeSpan.FromSeconds(2));
        result[0].OperacionTyp.Should().Be(OperacionTyps.OPLATA);
    }

    [Fact]
    public async Task NoDateNoEpoch_CreatesUnreachableItemDatedNow_NeverDropped()
    {
        var before = DateTime.Now.AddSeconds(-5);
        var sms = MakeSms("Test-Bank", "OPLATA Summa: 300,00 BYN Karta:1234");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle("message must never vanish silently");
        result[0].OperacionTyp.Should().Be(OperacionTyps.UNREACHABLE);
        result[0].Date.Should().BeAfter(before);
        result[0].UnreachableText.Should().NotBeNullOrWhiteSpace();
    }

    // ---- W2-4: sum/currency/labels ----

    [Fact]
    public async Task UnknownCurrency_QuarantinedUnreachable_NotZeroTypedItem()
    {
        var sms = MakeSms("Test-Bank", "OPLATA 22.11.2026 12:34:56 Summa: 500,00 UAH");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].OperacionTyp.Should().Be(OperacionTyps.UNREACHABLE);
        result[0].Sum.Should().Be(0m);
    }

    [Fact]
    public async Task NoRecognizedSum_QuarantinedUnreachable()
    {
        var sms = MakeSms("Test-Bank", "OPLATA 22.11.2026 12:34:56 Informacija po karte");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].OperacionTyp.Should().Be(OperacionTyps.UNREACHABLE);
        result[0].Sum.Should().Be(0m);
    }

    [Fact]
    public async Task ConfiguredPatternMiss_NoFirstAmountFallback()
    {
        // Amount present in text but NOT behind the configured "Summa:" label.
        var sms = MakeSms("Test-Bank", "OPLATA 22.11.2026 12:34:56 999,00 BYN bez metki");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].OperacionTyp.Should().Be(OperacionTyps.UNREACHABLE);
        result[0].Sum.Should().Be(0m);
    }

    [Fact]
    public async Task KartaAndBalance_UseCaptureGroups_GroupedBalanceParsed()
    {
        var sms = MakeSms("Test-Bank",
            "OPLATA 22.11.2026 12:34:56 Summa: 1 500,50 BYN Karta:4321 Balance:12 500.00 BYN");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].Karta.Should().Be(4321);
        result[0].Balance.Should().Be(12500.00m);
        result[0].Sum.Should().Be(1500.50m);
    }

    [Fact]
    public async Task BalanceBeforeSum_ConfiguredSumStillChosen()
    {
        var sms = MakeSms("Test-Bank",
            "OPLATA 22.11.2026 12:34:56 Balance:2 000,00 BYN Summa: 1 500,00 BYN");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].Sum.Should().Be(1500.00m);
    }

    [Fact]
    public async Task NegativeSum_NormalizedToAbsoluteValue()
    {
        var sms = MakeSms("Test-Bank", "OPLATA 22.11.2026 12:34:56 Summa: -150,50 BYN");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
        result[0].Sum.Should().Be(150.50m);
    }

    // ---- W2-5: sender normalization ----

    [Theory]
    [InlineData("Alfa-Bank", "alfa-bank", true)]
    [InlineData("Alfa-Bank", " Alfa-Bank ", true)]
    [InlineData("375291112233", "+375291112233", true)]
    [InlineData("+375291112233", "375291112233", true)]
    [InlineData("ASB.BY", "asb.by", true)]
    [InlineData("ASB.BY", "Mbank", false)]
    [InlineData(null, "ASB.BY", false)]
    [InlineData("ASB.BY", null, false)]
    public void SenderNormalization_Matches(string? configured, string? actual, bool expected)
    {
        SmsSenderNormalizer.Matches(configured, actual).Should().Be(expected);
    }

    [Fact]
    public async Task Parser_SenderCaseAndWhitespaceVariant_MatchesConfig()
    {
        var sms = MakeSms(" test-bank ", "OPLATA 22.11.2026 12:34:56 Summa: 10,00 BYN");
        var result = await Parse(new List<Sms> { sms });
        result.Should().ContainSingle();
    }

    // ---- W2-7: dedup ----

    private static DataItem Item(decimal sum, int karta, DateTime date, string sender = "Test-Bank")
    {
        var item = new DataItem(OperacionTyps.OPLATA, date) { Sum = sum, Karta = karta, SmsAdress = sender };
        item.HashId = date.AddMilliseconds(-(date.Second * 1000)).Ticks;
        return item;
    }

    [Fact]
    public void Dedup_IntraBatchExactDuplicates_CollapseToOne()
    {
        var d = new DateTime(2026, 1, 15, 10, 30, 0);
        var batch = new List<DataItem> { Item(100m, 1234, d), Item(100m, 1234, d.AddSeconds(45)) };
        var result = DatesRepositorio.DeduplicateBatch(batch, Array.Empty<DataItem>());
        result.Should().ContainSingle();
    }

    [Fact]
    public void Dedup_DistinctCardsSameMinuteSum_BothKeptFlaggedPotential()
    {
        var d = new DateTime(2026, 1, 15, 10, 30, 0);
        var batch = new List<DataItem> { Item(100m, 1234, d), Item(100m, 5678, d.AddSeconds(20)) };
        var result = DatesRepositorio.DeduplicateBatch(batch, Array.Empty<DataItem>());
        result.Should().HaveCount(2, "fuzzy collisions are kept, never hard-dropped");
        result.Should().Contain(x => x.IsPotentialDuplicate);
    }

    [Fact]
    public void Dedup_AgainstPersistedExact_Dropped()
    {
        var d = new DateTime(2026, 1, 15, 10, 30, 0);
        var existing = new List<DataItem> { Item(100m, 1234, d) };
        var batch = new List<DataItem> { Item(100m, 1234, d) };
        var result = DatesRepositorio.DeduplicateBatch(batch, existing);
        result.Should().BeEmpty();
    }

    // ---- W2-6: idempotent init ----

    private sealed class FakeSmsReader : ISmsReader
    {
        private EventHandler<Sms>? _handlers;
        public int SubscriberAdds { get; private set; }
        public int StartListeningCalls { get; private set; }
        public bool Listening { get; private set; }

        public event EventHandler<Sms> SmsReceived
        {
            add { _handlers += value; SubscriberAdds++; }
            remove { _handlers -= value; }
        }

        public Task<List<Sms>> GetAllSmsAsync(List<BankConfiguration> addressFilter)
            => Task.FromResult(new List<Sms>());

        public void StartListening(List<BankConfiguration> addressFilter)
        {
            StartListeningCalls++;
            Listening = true;
        }

        public void StopListening() => Listening = false;
    }

    [Fact]
    public async Task InitializeAsync_ThreeTimes_SingleSubscriptionAndSingleListen()
    {
        var reader = new FakeSmsReader();
        var permission = new Mock<IPermissionService>();
        permission.Setup(x => x.CheckSmsPermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageReadPermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        permission.Setup(x => x.CheckStorageWritePermissionAsync()).ReturnsAsync(PermissionStatus.Granted);
        var dataService = new Mock<IDataService>();
        dataService.Setup(x => x.ParseSmsToDataItemsAsync(It.IsAny<List<Sms>>(), It.IsAny<List<BankConfiguration>>()))
            .ReturnsAsync(new List<DataItem>());
        var uiService = new Mock<IUIService>();

        var tmpDb = Path.Combine(Path.GetTempPath(), $"finai-init-{Guid.NewGuid():N}.db");
        DatesRepositorio.DbPathOverride = tmpDb;
        DatesRepositorio.ClearStaticDataForTests();
        try
        {
            var service = new SmsProcessingService(reader, permission.Object, dataService.Object, uiService.Object,
                new AppConfiguration { Banks = new List<BankConfiguration> { TestBank() } });

            for (var i = 0; i < 3; i++)
            {
                await service.InitializeAsync(
                    () => Task.CompletedTask,
                    () => Task.CompletedTask,
                    _ => { },
                    handler => reader.SmsReceived += (EventHandler<Sms>)handler);
            }

            reader.StartListeningCalls.Should().Be(1, "initialization must be idempotent");
            reader.SubscriberAdds.Should().Be(1, "repeated init must not stack subscriptions");
        }
        finally
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            try { File.Delete(tmpDb); } catch { }
        }
    }

    // ---- Local real corpus (conditional) ----

    [LocalDataFact("Sms/bank-sms-sanitized.json")]
    public async Task RealSmsCorpus_EveryConfiguredSenderMessageProducesItem()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LocalDataFactAttribute.PathOf("Sms/bank-sms-sanitized.json")));
        var messages = doc.RootElement.EnumerateArray().ToList();
        messages.Count.Should().BeGreaterThan(1000);

        SmsParseRegex AsbRegex() => new SmsParseRegex { OperacionTyp = "^[A-Z]{1,}", Sum = @"(?<!\d)([0-9]{1,3}(?:[ \u00A0\u202F.,][0-9]{3})*(?:[.,][0-9]{1,2})?|[0-9]+(?:[.,][0-9]{1,2})?)(?= BYN\b| RUB\b)", Karta = "KARTA #([0-9]{4})", Date = @"(\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}:\d{2})", Descripton = "(.{1,})", Mcc = "MCC:(\\d{4})", Balance = @"OSTATOK ([0-9][0-9 \u00A0\u202F.,]*)" };
        var banks = new[]
        {
            new BankConfiguration { Name = "Belarusbank", SmsNumber = "ASB.BY", PaymentTemplates = new[] { "OPLATA" }, DepositTemplates = new[] { "ZACHISLENIE" }, CashTemplates = new[] { "NALICHNYE" },
                SmsParseRegex = AsbRegex() },
            new BankConfiguration { Name = "Belarusbank", SmsNumber = "Mbank", PaymentTemplates = new[] { "OPLATA" }, DepositTemplates = new[] { "ZACHISLENIE" }, CashTemplates = new[] { "NALICHNYE" },
                SmsParseRegex = AsbRegex() },
            new BankConfiguration { Name = "Alfa", SmsNumber = "Alfa-Bank", PaymentTemplates = new[] { "OPLATA" }, DepositTemplates = new[] { "ZACHISLENIE" }, CashTemplates = new[] { "NALICHNYE" },
                SmsParseRegex = new SmsParseRegex { OperacionTyp = "^[A-Za-z]+", Sum = @"([0-9][0-9 \u00A0\u202F.,]*)", Karta = "([0-9]{4})", Date = @"(\d{2}\.\d{2}\.\d{4})", Descripton = "(.{1,})", Mcc = "(\\d{4})", Balance = @"([0-9][0-9 \u00A0\u202F.,]*)" } },
        };

        var configured = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ASB.by", "Mbank", "Alfa-Bank" };
        var smsList = messages
            .Where(m => configured.Contains(m.GetProperty("sender").GetString() ?? ""))
            .Select(m =>
            {
                var sms = new Sms();
                sms.setAddress(m.GetProperty("sender").GetString());
                sms.setMsg(m.GetProperty("body").GetString());
                if (m.TryGetProperty("date", out var d) && DateTimeOffset.TryParse(d.GetString(), out var dto))
                    sms.setTime(dto.ToUnixTimeMilliseconds().ToString());
                return sms;
            })
            .ToList();

        var result = await new SmsTransactionParser().ParseAsync(smsList, banks.ToList());

        result.Should().HaveCount(smsList.Count, "every configured-sender message must produce an item (quarantine instead of silent drop)");
        result.Count(i => i.OperacionTyp != OperacionTyps.UNREACHABLE && i.Sum > 0)
            .Should().BeGreaterThan(500, "real corpus is dominated by genuine bank operations");
    }
}
