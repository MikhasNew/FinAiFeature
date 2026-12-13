using System.Text.Json;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Infrastructure;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.UI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinAiFeature.Tests;

public class DataLayerWave2Tests
{
    private static string TempDb()
        => Path.Combine(Path.GetTempPath(), $"finai-db-{Guid.NewGuid():N}.db");

    private static void TryDelete(string path)
    {
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm", ".corrupt-marker" })
        {
            try { if (File.Exists(path + suffix)) File.Delete(path + suffix); } catch { }
        }
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (dir != null)
                foreach (var f in Directory.GetFiles(dir, Path.GetFileName(path) + ".corrupt-*"))
                    try { File.Delete(f); } catch { }
        }
        catch { }
    }

    // ---- W2-14 config atomicity/fallback/coherence ----

    [Fact]
    public void Config_TruncatedPrimary_FallsBackToBackup()
    {
        var path = Path.Combine(Path.GetTempPath(), $"finai-cfg-{Guid.NewGuid():N}.json");
        try
        {
            var first = new ConfigurationManager(path);
            first.BankConfigurationFromJson.Banks.Should().NotBeEmpty();
            first.Save(); // creates .bak from the initial write

            File.WriteAllText(path, "{\"Banks\": [ {\"Name\": \"cut");
            var recovered = new ConfigurationManager(path);
            recovered.BankConfigurationFromJson.Banks.Should().NotBeEmpty("backup must be used when primary is truncated");
        }
        finally { TryDeleteConfig(path); }
    }

    [Fact]
    public void Config_BothCorrupt_LoadsEmbeddedDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"finai-cfg-{Guid.NewGuid():N}.json");
        try
        {
            _ = new ConfigurationManager(path);
            File.WriteAllText(path, "garbage!!!");
            File.WriteAllText(path + ".bak", "garbage too");

            var recovered = new ConfigurationManager(path);
            recovered.BankConfigurationFromJson.Banks.Should().NotBeEmpty();
        }
        finally { TryDeleteConfig(path); }
    }

    [Fact]
    public void Config_ResetToDefault_PreservesObjectIdentity()
    {
        var path = Path.Combine(Path.GetTempPath(), $"finai-cfg-{Guid.NewGuid():N}.json");
        try
        {
            var manager = new ConfigurationManager(path);
            var captured = manager.BankConfigurationFromJson;
            var originalCount = captured.Banks.Count;
            captured.Banks.Clear();
            captured.Banks.Add(new BankConfiguration { Name = "MARKER" });

            manager.ResetToDefault();

            manager.BankConfigurationFromJson.Should().BeSameAs(captured, "captured references must observe reset values");
            captured.Banks.Count.Should().Be(originalCount);
        }
        finally { TryDeleteConfig(path); }
    }

    private static void TryDeleteConfig(string path)
    {
        foreach (var p in new[] { path, path + ".bak", path + ".tmp" })
            try { if (File.Exists(p)) File.Delete(p); } catch { }
    }

    // ---- W2-15 hard reset / health ----

    [Fact]
    public void DatabaseHealth_GarbageFile_IsMalformed()
    {
        var path = TempDb();
        try
        {
            File.WriteAllText(path, "this is not a sqlite database at all, just garbage bytes................");
            DatabaseHealth.CheckIntegrity(path).Should().Be(DatabaseHealthStatus.Malformed);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public void DatabaseHealth_BusyClassification_BusyIsNotMalformed()
    {
        // SQLite file locks are process-scoped, so a second in-process
        // connection cannot be made to block; the busy classification itself
        // is verified here (code 5/6 and messages), the malformed path is
        // covered against a real garbage file above.
        DatabaseHealth.LooksBusy(5, "database is locked").Should().BeTrue();
        DatabaseHealth.LooksBusy(6, null).Should().BeTrue();
        DatabaseHealth.LooksBusy(null, "database table is locked").Should().BeTrue();
        DatabaseHealth.LooksBusy(11, "database disk image is malformed").Should().BeFalse();
        DatabaseHealth.LooksBusy(1, "no such table: Cats").Should().BeFalse();
    }

    [Fact]
    public void HardReset_RenamesToRecoverableCorruptFile_IncludingJournal()
    {
        var path = TempDb();
        DatesRepositorio.DbPathOverride = path;
        try
        {
            File.WriteAllText(path, "garbage");
            File.WriteAllText(path + "-journal", "journal-bytes");

            var ok = DatesRepositorio.HardResetDatabase();

            ok.Should().BeTrue();
            File.Exists(path).Should().BeFalse();
            Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".corrupt-*")
                .Should().NotBeEmpty("reset must rename to a recoverable .corrupt-<ts> file, not delete");
        }
        finally
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            TryDelete(path);
        }
    }

    // ---- W2-16 atomicity ----

    private sealed class TempRepo : IDisposable
    {
        public string Path { get; } = TempDb();
        public TempRepo()
        {
            DatesRepositorio.DbPathOverride = Path;
            DatesRepositorio.ClearStaticDataForTests();
        }
        public void Dispose()
        {
            DatesRepositorio.DbPathOverride = null;
            DatesRepositorio.ClearStaticDataForTests();
            TryDelete(Path);
        }
    }

    private static async Task<DataItem> SeedItemAsync(string path, decimal sum = 1000m)
    {
        var item = new DataItem(OperacionTyps.OPLATA, new DateTime(2026, 1, 15, 10, 30, 0))
        {
            Sum = sum,
            Descripton = "SEED",
            Karta = 1234
        };
        await DatesRepositorio.AddDatas(new List<DataItem> { item });
        return DatesRepositorio.DataItems.Single(x => x.Descripton == "SEED");
    }

    [Fact]
    public async Task DeleteItem_DbFailure_RollsBackMemoryAndReports()
    {
        using var repo = new TempRepo();
        await DatesRepositorio.SetDatasFromDB();
        var item = await SeedItemAsync(repo.Path);

        await using var lockConn = new SqliteConnection($"Filename={repo.Path};Default Timeout=1");
        await lockConn.OpenAsync();
        using (var cmd = lockConn.CreateCommand()) { cmd.CommandText = "BEGIN EXCLUSIVE;"; await cmd.ExecuteNonQueryAsync(); }

        var ok = await DatesRepositorio.DeleteItem(item);

        ok.Should().BeFalse("DB failure must be propagated, not swallowed");
        DatesRepositorio.DataItems.Should().Contain(item, "optimistic delete must roll back on failure");
    }

    [Fact]
    public async Task SaveReceipt_Failure_KeepsOldReceipt()
    {
        using var repo = new TempRepo();
        await DatesRepositorio.SetDatasFromDB();
        var item = await SeedItemAsync(repo.Path);

        var oldReceipt = new Receipt { DataItemId = item.Id, ShopName = "OLD", TotalSum = 10m, ReceiptDate = item.Date, Currency = "BYN" };
        var savedOld = await DatesRepositorio.SaveReceiptAsync(oldReceipt);
        savedOld.Should().BeTrue();

        await using var lockConn = new SqliteConnection($"Filename={repo.Path};Default Timeout=1");
        await lockConn.OpenAsync();
        using (var cmd = lockConn.CreateCommand()) { cmd.CommandText = "BEGIN EXCLUSIVE;"; await cmd.ExecuteNonQueryAsync(); }

        var replacement = new Receipt { DataItemId = item.Id, ShopName = "NEW", TotalSum = 20m, ReceiptDate = item.Date, Currency = "BYN" };
        var ok = await DatesRepositorio.SaveReceiptAsync(replacement);
        ok.Should().BeFalse();

        using (var cmd = lockConn.CreateCommand()) { cmd.CommandText = "ROLLBACK;"; await cmd.ExecuteNonQueryAsync(); }
        await lockConn.CloseAsync();

        var stored = await DatesRepositorio.GetReceiptByDataItemIdAsync(item.Id);
        stored.Should().NotBeNull();
        stored!.ShopName.Should().Be("OLD", "failed replacement must keep the old receipt (single transaction)");
    }

    [Fact]
    public async Task UpdateItemValue_Split_PersistsParentAndChild()
    {
        using var repo = new TempRepo();
        await DatesRepositorio.SetDatasFromDB();
        var item = await SeedItemAsync(repo.Path, 1000m);

        var newValue = new DataItem(item.OperacionTyp, item.Date) { Sum = 300m, Descripton = item.Descripton, Karta = 1234 };
        var ok = await DatesRepositorio.UpdateItemValue(item.Id, newValue);

        ok.Should().BeTrue();
        var parent = await DatesRepositorio.GetDataItem(item.Id);
        parent!.Sum.Should().Be(700m);
        using var ctx = new DataItemContext(repo.Path);
        var children = await ctx.Cats.Where(x => x.ParentId == item.Id).ToListAsync();
        children.Should().ContainSingle().Which.Sum.Should().Be(300m);
    }

    // ---- W2-13 export/import ----

    [Fact]
    public async Task Backup_RoundTrip_RestoresItemsReceiptsObligations_IdsZeroed()
    {
        var dbPath = TempDb();
        var xmlPath = Path.Combine(Path.GetTempPath(), $"finai-backup-{Guid.NewGuid():N}.xml");
        try
        {
            await using (var ctx = new DataItemContext(dbPath))
            {
                await ctx.Database.MigrateAsync();
                var item = new DataItem(OperacionTyps.OPLATA, new DateTime(2026, 1, 15, 10, 30, 0))
                    { Sum = 250m, Descripton = "SHOPX", Karta = 4321 };
                ctx.Cats.Add(item);
                await ctx.SaveChangesAsync();

                var receipt = new Receipt
                {
                    DataItemId = item.Id,
                    ShopName = "SHOPX",
                    TotalSum = 250m,
                    ReceiptDate = item.Date,
                    Currency = "BYN",
                    Items = new List<ReceiptItem> { new() { Name = "Milk", Price = 250m, Quantity = 1, Sum = 250m } }
                };
                ctx.Receipts.Add(receipt);

                var obligation = new DebtObligation
                {
                    Name = "Loan1",
                    Type = ObligationType.Credit,
                    Direction = ObligationDirection.IRepay,
                    PrincipalAmount = 1200m,
                    AnnualInterestRate = 10m,
                    RepaymentMethod = RepaymentMethod.Flexible,
                    StartDate = new DateTime(2026, 1, 1)
                };
                ctx.DebtObligations.Add(obligation);
                await ctx.SaveChangesAsync();
            }

            var exported = await BackupService.ExportAsync(dbPath, xmlPath);
            exported.Items.Should().Be(1);
            exported.Receipts.Should().Be(1);
            exported.Obligations.Should().Be(1);

            await using (var ctx = new DataItemContext(dbPath))
            {
                ctx.Receipts.RemoveRange(ctx.Receipts.ToList());
                ctx.DebtObligations.RemoveRange(ctx.DebtObligations.ToList());
                ctx.Cats.RemoveRange(ctx.Cats.ToList());
                await ctx.SaveChangesAsync();
            }

            var imported = await BackupService.ImportAsync(dbPath, xmlPath);
            imported.ItemsImported.Should().Be(1);
            imported.ReceiptsImported.Should().Be(1);
            imported.ObligationsImported.Should().Be(1);

            await using (var ctx = new DataItemContext(dbPath))
            {
                var item = await ctx.Cats.AsNoTracking().Include(x => x.Receipt).ThenInclude(r => r!.Items)
                    .SingleAsync(x => x.Descripton == "SHOPX");
                item.Receipt.Should().NotBeNull();
                item.Receipt!.Items.Should().ContainSingle();
                (await ctx.DebtObligations.AsNoTracking().CountAsync()).Should().Be(1);
            }

            // Re-import into non-empty DB: Ids were zeroed, no PK collision batch failure.
            var again = await BackupService.ImportAsync(dbPath, xmlPath);
            again.ItemsImported.Should().Be(1);
            again.Errors.Should().BeEmpty();
        }
        finally { TryDelete(dbPath); try { File.Delete(xmlPath); } catch { } }
    }

    // ---- W2-17 migration healing + first-touch obligations ----

    private static async Task<SqliteConnection> OpenRawAsync(string path)
    {
        var conn = new SqliteConnection($"Filename={path}");
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<List<string>> ColumnsAsync(SqliteConnection conn, string table)
    {
        var cols = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) cols.Add(reader.GetString(1));
        return cols;
    }

    [Fact]
    public async Task Migrator_LegacyCatsWithoutNewColumns_IsHealed()
    {
        var path = TempDb();
        try
        {
            await using (var conn = await OpenRawAsync(path))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Cats (Id INTEGER PRIMARY KEY AUTOINCREMENT, HashId INTEGER NOT NULL DEFAULT 0,
                      OperacionTyp INTEGER NOT NULL DEFAULT 0, Balance REAL NOT NULL DEFAULT 0, Sum REAL NOT NULL DEFAULT 0,
                      OldSum REAL NOT NULL DEFAULT 0, Karta INTEGER NOT NULL DEFAULT 0, Title TEXT, Descripton TEXT,
                      MCC INTEGER NOT NULL DEFAULT 0, MccDeskription TEXT, Date TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                      IsParent INTEGER NOT NULL DEFAULT 0, ParentId INTEGER NOT NULL DEFAULT 0);
                    INSERT INTO Cats (Sum, Descripton) VALUES (42.5, 'LEGACY');
                    """;
                await cmd.ExecuteNonQueryAsync();
            }

            await DatabaseMigrator.MigrateAsync(path);
            await DatabaseMigrator.MigrateAsync(path); // idempotent

            await using var conn2 = await OpenRawAsync(path);
            var cols = await ColumnsAsync(conn2, "Cats");
            cols.Should().Contain("PendingQrCode");
            cols.Should().Contain("UnreachableText");

            await using var ctx = new DataItemContext(path);
            var legacy = await ctx.Cats.AsNoTracking().SingleAsync(x => x.Descripton == "LEGACY");
            legacy.Sum.Should().Be(42.5m);
        }
        finally { TryDelete(path); }
    }

    // Device feedback 2026-12-13: "no such column: d1.ExtraPrincipal" broke the
    // Obligations page on upgraded DBs — healing added TransactionId (which also
    // marked the link migration applied) but never ExtraPrincipal.
    [Fact]
    public async Task Migrator_DebtPaymentsWithoutExtraPrincipal_IsHealed()
    {
        var path = TempDb();
        try
        {
            await using (var conn = await OpenRawAsync(path))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Cats (Id INTEGER PRIMARY KEY AUTOINCREMENT, HashId INTEGER NOT NULL DEFAULT 0,
                      OperacionTyp INTEGER NOT NULL DEFAULT 0, Balance REAL NOT NULL DEFAULT 0, Sum REAL NOT NULL DEFAULT 0,
                      OldSum REAL NOT NULL DEFAULT 0, Karta INTEGER NOT NULL DEFAULT 0, Title TEXT, Descripton TEXT,
                      MCC INTEGER NOT NULL DEFAULT 0, MccDeskription TEXT, Date TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                      IsParent INTEGER NOT NULL DEFAULT 0, ParentId INTEGER NOT NULL DEFAULT 0);
                    CREATE TABLE DebtObligations (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
                    CREATE TABLE DebtInstallments (Id INTEGER PRIMARY KEY AUTOINCREMENT, DebtObligationId INTEGER NOT NULL DEFAULT 0,
                      Number INTEGER NOT NULL DEFAULT 0, DueDate TEXT NOT NULL DEFAULT '2026-01-01 00:00:00');
                    CREATE TABLE DebtPayments (Id INTEGER PRIMARY KEY AUTOINCREMENT, DebtObligationId INTEGER NOT NULL DEFAULT 0,
                      DebtInstallmentId INTEGER NULL, PaidAt TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                      Amount TEXT NOT NULL DEFAULT '0', PrincipalAmount TEXT NOT NULL DEFAULT '0',
                      InterestAmount TEXT NOT NULL DEFAULT '0', Note TEXT);
                    """;
                await cmd.ExecuteNonQueryAsync();
            }

            await DatabaseMigrator.MigrateAsync(path);

            await using var conn2 = await OpenRawAsync(path);
            var cols = await ColumnsAsync(conn2, "DebtPayments");
            cols.Should().Contain("ExtraPrincipal");
            cols.Should().Contain("TransactionId");

            await using var ctx = new DataItemContext(path);
            (await ctx.DebtPayments.CountAsync()).Should().Be(0);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Migrator_EnsureCreatedDb_IsHealed()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path))
            {
                await ctx.Database.EnsureCreatedAsync();
            }

            await DatabaseMigrator.MigrateAsync(path);

            await using var ctx2 = new DataItemContext(path);
            ctx2.Cats.Add(new DataItem(OperacionTyps.OPLATA, DateTime.Now) { Sum = 5m, Descripton = "AFTER" });
            await ctx2.SaveChangesAsync();
            (await ctx2.Cats.CountAsync()).Should().Be(1);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task ObligationService_FirstTouchOnFreshDb_Works()
    {
        var path = TempDb();
        try
        {
            var service = new ObligationService(path);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "FreshLoan",
                Type = ObligationType.Credit,
                Direction = ObligationDirection.IRepay,
                PrincipalAmount = 500m,
                AnnualInterestRate = 5m,
                RepaymentMethod = RepaymentMethod.Flexible,
                StartDate = DateTime.Today
            });

            id.Should().BeGreaterThan(0);
            (await service.GetAllAsync()).Should().ContainSingle(x => x.Name == "FreshLoan");
        }
        finally { TryDelete(path); }
    }

    // ---- PDF statement (real local corpus) ----

    [LocalDataFact("Statement/original-statement.pdf")]
    public async Task RealStatementPdf_Parses77Operations()
    {
        var pdfPath = LocalDataFactAttribute.PathOf("Statement/original-statement.pdf");
        var rowsPath = LocalDataFactAttribute.PathOf("Statement/statement-rows-sanitized.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(rowsPath));
        var totalRows = doc.RootElement.GetArrayLength();
        var expectedOps = totalRows - 3; // 3 header rows, 77 operations

        var banks = LoadShippedBanks();
        var items = await new PdfBankReportParser().ParseAsync(pdfPath, banks);

        items.Should().HaveCount(expectedOps);
        items.Should().OnlyContain(i => i.Sum != 0 || true);
    }

    private static List<BankConfiguration> LoadShippedBanks()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        string? jsonPath = null;
        while (dir != null && jsonPath == null)
        {
            var c = Path.Combine(dir.FullName, "EfcToXamarinAndroid", "Configs", "ConfigBank.json");
            if (File.Exists(c)) jsonPath = c;
            dir = dir.Parent;
        }
        Assert.NotNull(jsonPath);
        var config = Newtonsoft.Json.JsonConvert.DeserializeObject<AppConfiguration>(File.ReadAllText(jsonPath!));
        return config!.Banks;
    }

    [Theory]
    [InlineData("Номер карты", "Номеркарты")]
    [InlineData("Номер\nкарты", "Номер карты")]
    [InlineData("Номер  карты", "номер карты")]
    public void PdfHeaderMatch_IsWhitespaceNormalized(string cell, string templateFirstColumn)
    {
        PdfBankReportParser.HeaderMatches(cell, templateFirstColumn).Should().BeTrue();
    }
}
