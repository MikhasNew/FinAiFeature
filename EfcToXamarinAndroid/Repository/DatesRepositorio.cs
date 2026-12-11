using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Filters;
using EfcToXamarinAndroid.Core.Parsers;
using Microsoft.EntityFrameworkCore;

using System;
using System.Collections.Generic;

using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Repository
{
    public static class DatesRepositorio
    {
        public static List<DataItem> DataItems { get; private set; } = new List<DataItem>();
        public static int NewDataItemsCount { get; private set; }
        public static List<DataItem> NewDataItems { get; set; }//will muve  

        public static List<DataItem> Payments = new List<DataItem>();
        public static List<DataItem> Deposits = new List<DataItem>();
        public static List<DataItem> Cashs = new List<DataItem>();
        public static List<DataItem> Unreachable = new List<DataItem>();

        private static readonly string dbFolder = System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal);
        private static readonly string fileName = "Cats.db";

        /// <summary>Test seam (I1): redirect all DB access to a temp file. Null in production.</summary>
        public static string? DbPathOverride { get; set; }

        public static string DbFullPath => DbPathOverride ?? Path.Combine(dbFolder, fileName);

        /// <summary>Test seam (I1): reset in-memory static state between tests.</summary>
        public static void ClearStaticDataForTests()
        {
            DataItems = new List<DataItem>();
            NewDataItems = new List<DataItem>();
            NewDataItemsCount = 0;
            Payments.Clear(); Deposits.Clear(); Cashs.Clear(); Unreachable.Clear();
        }

        /// <summary>
        /// Pure dedup core (W2-7, decision §5.3): exact-key duplicates
        /// (minute + sum + card + normalized sender + type) against both the
        /// persisted set AND the batch accumulator are dropped; fuzzy
        /// collisions (minute + sum) are KEPT and flagged IsPotentialDuplicate.
        /// </summary>
        public static List<DataItem> DeduplicateBatch(List<DataItem> incoming, IReadOnlyList<DataItem> existing)
        {
            var accepted = new List<DataItem>();
            if (incoming == null) return accepted;

            bool SameSum(DataItem a, DataItem b) =>
                Math.Abs(a.Sum) == Math.Abs(b.Sum) || a.OldSum == b.Sum || b.OldSum == a.Sum;

            bool Exact(DataItem a, DataItem b) =>
                a.HashId == b.HashId && SameSum(a, b) && a.Karta == b.Karta &&
                a.OperacionTyp == b.OperacionTyp &&
                Services.SmsSenderNormalizer.Matches(a.SmsAdress, b.SmsAdress);

            bool Fuzzy(DataItem a, DataItem b) =>
                a.HashId == b.HashId && SameSum(a, b);

            foreach (var item in incoming)
            {
                var exact = existing.FirstOrDefault(x => Exact(x, item))
                            ?? accepted.FirstOrDefault(x => Exact(x, item));
                if (exact != null)
                {
                    bool hasMoreInfo = (item.Receipt != null && exact.Receipt == null) ||
                                       (!string.IsNullOrEmpty(item.PendingQrCode) && string.IsNullOrEmpty(exact.PendingQrCode));
                    if (!hasMoreInfo) continue; // exact duplicate: drop
                    item.IsPotentialDuplicate = true;
                    item.IsNewDataItem = true;
                    accepted.Add(item);
                    continue;
                }

                var fuzzy = existing.FirstOrDefault(x => Fuzzy(x, item))
                            ?? accepted.FirstOrDefault(x => Fuzzy(x, item));
                if (fuzzy != null) item.IsPotentialDuplicate = true;
                item.IsNewDataItem = true;
                accepted.Add(item);
            }
            return accepted;
        }

        public static event EventHandler PaymentsChanged;
        public static event EventHandler DepositsChanged;
        public static event EventHandler CashsChanged;
        public static event EventHandler UnreachableChanged;
        public static async Task<bool> SetDatasFromDB()
        {
            // Убрали try-catch для проброса ошибок в ViewModel
            // Single migration entry point with legacy healing (W2-17).
            await Infrastructure.DatabaseMigrator.MigrateAsync(DbFullPath);
            using (var db = new DataItemContext(DbFullPath))
            {

                if (DataItems.Count == 0)
                {
                    DataItems = await db.Cats.AsNoTracking().ToListAsync();
                    UpdateAutLists(DataItems);
                }
            }
            return true;
        }

        private static async Task EnsureMigrationHistory(DataItemContext db)
        {
            try 
            {
                var connection = db.Database.GetDbConnection();
                await connection.OpenAsync();
                
                // --- FIX 1: Legacy "UnreachableText" migration ---
                bool catsTableExists = await TableExists(connection, "Cats");

                // Если таблицы Cats нет, значит база пустая или совсем новая - ничего не делаем, миграции сами накатятся
                if (catsTableExists)
                {
                    await InjectMigrationIfMissing(connection, "20220816143004_UnreachableText", "3.1.0");
                }

                // --- FIX 2: "AddReceiptsTable" migration (consolidated) ---
                bool receiptsTableExists = await TableExists(connection, "Receipts");

                if (receiptsTableExists)
                {
                    // Check if new column exists
                    bool columnExists = false;
                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "PRAGMA table_info(Receipts);";
                        using (var reader = await cmd.ExecuteReaderAsync())
                        {
                            while (await reader.ReadAsync())
                            {
                                var name = reader["name"].ToString();
                                if (name == "ReceiptDateString")
                                {
                                    columnExists = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!columnExists)
                    {
                        using (var cmd = connection.CreateCommand())
                        {
                            cmd.CommandText = "ALTER TABLE Receipts ADD COLUMN ReceiptDateString TEXT NULL;";
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }

                    // Mark migration as applied so EF doesn't try to create tables
                    await InjectMigrationIfMissing(connection, "20260113183533_AddReceiptsTable", "8.0.0");
                }

                // --- FIX 3: "AddPendingQrCode" migration ---
                if (catsTableExists)
                {
                    bool pendingQrCodeExists = await ColumnExists(connection, "Cats", "PendingQrCode");
                    
                    if (!pendingQrCodeExists)
                    {
                        using (var cmd = connection.CreateCommand())
                        {
                            cmd.CommandText = "ALTER TABLE Cats ADD COLUMN PendingQrCode TEXT NULL;";
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                    
                    await InjectMigrationIfMissing(connection, "20260114191500_AddPendingQrCode", "9.0.0");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"EnsureMigrationHistory Error: {ex}");
            }
            finally
            {
                if (db.Database.GetDbConnection().State == System.Data.ConnectionState.Open)
                    db.Database.CloseConnection();
            }
        }

        private static async Task<bool> TableExists(System.Data.Common.DbConnection connection, string tableName)
        {
             using (var cmd = connection.CreateCommand())
             {
                 cmd.CommandText = $"SELECT count(*) FROM sqlite_master WHERE type='table' AND name='{tableName}';";
                 var result = await cmd.ExecuteScalarAsync();
                 return (Convert.ToInt32(result) > 0);
             }
        }

        private static async Task<bool> ColumnExists(System.Data.Common.DbConnection connection, string tableName, string columnName)
        {
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA table_info({tableName});";
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var name = reader["name"].ToString();
                        if (name == columnName)
                            return true;
                    }
                }
            }
            return false;
        }

        private static async Task InjectMigrationIfMissing(System.Data.Common.DbConnection connection, string migrationId, string productVersion)
        {
            // 1. Проверяем таблицу истории
            bool historyTableExists = await TableExists(connection, "__EFMigrationsHistory");

            // 2. Если таблицы истории нет, создаем её (чтобы можно было вставить запись)
            if (!historyTableExists)
            {
                 using (var cmd = connection.CreateCommand())
                 {
                     cmd.CommandText = "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL);";
                     await cmd.ExecuteNonQueryAsync();
                 }
            }

            // 3. Проверяем, есть ли уже эта миграция
            bool migrationExists = false;
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"SELECT count(*) FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{migrationId}';";
                var result = await cmd.ExecuteScalarAsync();
                migrationExists = (Convert.ToInt32(result) > 0);
            }

            // 4. Инжектим, если нет
            if (!migrationExists)
            {
                System.Diagnostics.Debug.WriteLine($"FIX: Injecting migration {migrationId} into history...");
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = $"INSERT OR IGNORE INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{migrationId}', '{productVersion}');";
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }
        public static async Task<bool> AddDatas(List<DataItem> dataItems)
        {
            //var newDataItems = new List<DataItem>();
            var newDataItems = GetNewDatas(dataItems);
            NewDataItems = newDataItems;//will move
            DiagnosticsRuntime.Current?.Breadcrumb("db.add", new Dictionary<string, object?>
            {
                ["requested"] = dataItems?.Count ?? 0,
                ["new"] = newDataItems.Count
            });
            try
            {
                using (var db = new DataItemContext(DbFullPath))
                {
                    await Infrastructure.DatabaseMigrator.MigrateAsync(DbFullPath);
                    if (newDataItems.Count > 0)
                    {
                        await db.Cats.AddRangeAsync(newDataItems);
                        await db.SaveChangesAsync();
                        DataItems.AddRange(newDataItems);
                        UpdateAutLists(DataItems);
                        DiagnosticsRuntime.Current?.LogInfo("Db.ItemsAdded", "Data items saved",
                            new Dictionary<string, object?> { ["count"] = newDataItems.Count });
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.ToString());
                DiagnosticsRuntime.Current?.LogError("Db.AddFailed", ex, "Failed to save data items",
                    new Dictionary<string, object?> { ["count"] = newDataItems.Count });
                return false;
            }
        }
        /// <summary>
        /// Optimistic delete with rollback (W2-16): on DB failure the item is
        /// restored to memory at its original position and false is returned.
        /// </summary>
        public static async Task<bool> DeleteItem(DataItem dataItem)
        {
            var index = DataItems.IndexOf(dataItem);
            if (index >= 0)
            {
                DataItems.RemoveAt(index);
                UpdateAutLists(DataItems);
            }

            try
            {
                using (var db = new DataItemContext(DbFullPath))
                {
                    await Infrastructure.DatabaseMigrator.MigrateAsync(DbFullPath);
                    var tracked = await db.Cats.SingleOrDefaultAsync(x => x.Id == dataItem.Id);
                    if (tracked != null)
                    {
                        db.Cats.Remove(tracked);
                        await db.SaveChangesAsync();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.ToString());
                DiagnosticsRuntime.Current?.LogError("Db.DeleteFailed", ex, "Failed to delete item; memory rolled back");
                if (index >= 0 && !DataItems.Contains(dataItem))
                {
                    DataItems.Insert(Math.Min(index, DataItems.Count), dataItem);
                    UpdateAutLists(DataItems);
                }
                return false;
            }
        }
        public static async Task<bool> DeleteAllItems()
        {
            // NOTE: Do NOT wrap SqliteException here — let it propagate so callers
            // (e.g. ClearDatabaseAsync) can offer a hard-reset path to the user.
            using (var db = new DataItemContext(DbFullPath))
            {
                var allItems = await db.Cats.ToListAsync();
                db.Cats.RemoveRange(allItems);
                await db.SaveChangesAsync();
            }
            DataItems.Clear();
            UpdateAutLists(DataItems);
            DiagnosticsRuntime.Current?.LogInfo("Db.AllDeleted", "All data items were deleted");
            return true;
        }
        public static List<DataItem> GetNewDatas(List<DataItem> dataItems)
            => DeduplicateBatch(dataItems, DataItems);
        public static void ClearNewDatasRemuveAll()
        {
            NewDataItems.Clear();
        }

        public static void UnCheckNewItems(int tabIndex)
        {
            switch (tabIndex)
            {
                case 0:
                    Payments.Where(x => x.IsNewDataItem == true).ToList().ForEach(x => x.IsNewDataItem = false);
                    PaymentsChanged?.Invoke(Payments, EventArgs.Empty);
                    break;
                case 1:
                    Deposits.Where(x => x.IsNewDataItem == true).ToList().ForEach(x => x.IsNewDataItem = false);
                    DepositsChanged?.Invoke(Deposits, EventArgs.Empty);
                    break;
                case 2:
                    Cashs.Where(x => x.IsNewDataItem == true).ToList().ForEach(x => x.IsNewDataItem = false);
                    CashsChanged?.Invoke(Cashs, EventArgs.Empty);
                    break;
                case 3:
                    Unreachable.Where(x => x.IsNewDataItem == true).ToList().ForEach(x => x.IsNewDataItem = false);
                    UnreachableChanged?.Invoke(Unreachable, EventArgs.Empty);
                    break;
                default:
                    break;
            }
        }
        private static void UpdateAutLists(List<DataItem> dataItems)
        {
            //  var stopWatch = new Stopwatch();
            //  stopWatch.Start();

            List<DataItem> ordetDataItems = dataItems.OrderBy(x => x.Date).Reverse().ToList();
            if (!GetPayments(ordetDataItems).SequenceEqual(Payments))
            {
                Payments.Clear();
                Payments.AddRange(GetPayments(ordetDataItems));
                PaymentsChanged?.Invoke(Payments, EventArgs.Empty);
            }
            if (!GetDeposits(ordetDataItems).SequenceEqual(Deposits))
            {
                Deposits.Clear();
                Deposits.AddRange(GetDeposits(ordetDataItems));
                DepositsChanged?.Invoke(Deposits, EventArgs.Empty);
            }
            if (!GetCashs(ordetDataItems).SequenceEqual(Cashs))
            {
                Cashs.Clear();
                Cashs.AddRange(GetCashs(ordetDataItems));
                CashsChanged?.Invoke(Cashs, EventArgs.Empty);
            }
            if (!GetUnreachable(ordetDataItems).SequenceEqual(Unreachable))
            {
                Unreachable.Clear();
                Unreachable.AddRange(GetUnreachable(ordetDataItems));
                UnreachableChanged?.Invoke(Unreachable, EventArgs.Empty);
            }

            // stopWatch.Stop();
            // Console.WriteLine(stopWatch.Elapsed);
        }
        private static void UpdateItemsViews(List<DataItem> dataItems)
        {
            List<DataItem> ordetDataItems = dataItems.OrderBy(x => x.Date).Reverse().ToList();
            if (dataItems.Any(x => x.OperacionTyp == OperacionTyps.OPLATA))
            {
                PaymentsChanged?.Invoke(Payments, EventArgs.Empty);
            }
            if (dataItems.Any(x => x.OperacionTyp == OperacionTyps.ZACHISLENIE))
            {
                DepositsChanged?.Invoke(Payments, EventArgs.Empty);
            }
            if (dataItems.Any(x => x.OperacionTyp == OperacionTyps.NALICHNYE))
            {
                PaymentsChanged?.Invoke(Payments, EventArgs.Empty);
            }
            if (dataItems.Any(x => x.OperacionTyp == OperacionTyps.UNREACHABLE))
            {
                UnreachableChanged?.Invoke(Payments, EventArgs.Empty);
            }
        }
        /// <summary>
        /// Single-transaction update (W2-16): parent change and split-child
        /// insert persist together or not at all; memory is mutated only after
        /// the DB save succeeds. Returns false (memory untouched) on failure.
        /// </summary>
        public static async Task<bool> UpdateItemValue(int id, DataItem newValue)
        {
            var item = DataItems.SingleOrDefault(x => x.Id == id);
            if (item == null) return false;

            var isSplit = item.Sum > newValue.Sum;
            DataItem? child = null;
            if (isSplit)
            {
                child = newValue;
                while (DataItems.Any(x => x.Date == child.Date))
                    child.Date = child.Date.Second == 59
                        ? child.Date.AddSeconds(-59)
                        : child.Date.AddSeconds(1);
                child.ParentId = item.Id;
            }

            try
            {
                using var db = new DataItemContext(DbFullPath);
                await Infrastructure.DatabaseMigrator.MigrateAsync(DbFullPath);
                var result = await db.Cats.SingleOrDefaultAsync(x => x.Id == id);
                if (result == null) return false;

                if (isSplit)
                {
                    result.SetNewValues(result);
                    result.Sum = result.Sum - newValue.Sum;
                    db.Cats.Add(child!);
                }
                else
                {
                    result.SetNewValues(newValue);
                }

                await db.SaveChangesAsync();

                // Mirror to memory only after the transaction committed.
                if (isSplit)
                {
                    item.SetNewValues(item);
                    item.Sum = item.Sum - newValue.Sum;
                    if (child != null && !DataItems.Contains(child))
                        DataItems.Add(child);
                }
                else
                {
                    item.SetNewValues(newValue);
                }

                UpdateAutLists(DataItems);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.ToString());
                DiagnosticsRuntime.Current?.LogError("Db.UpdateFailed", ex, "Failed to update item; memory unchanged");
                return false;
            }
        }

        public static async Task<int> ReclassifySmsTransactionsAsync(
            string smsAddress,
            string unreachableOperationType,
            OperacionTyps operationType)
        {
            var matchingItems = DataItems
                .Where(x =>
                    x.OperacionTyp == OperacionTyps.UNREACHABLE &&
                    string.Equals(x.SmsAdress, smsAddress, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.UnreachableOperacionTyp, unreachableOperationType, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matchingItems.Count == 0)
                return 0;

            var matchingIds = matchingItems.Select(x => x.Id).ToArray();
            using (var db = new DataItemContext(DbFullPath))
            {
                var records = await db.Cats.Where(x => matchingIds.Contains(x.Id)).ToListAsync();
                foreach (var record in records)
                    record.SetOperTyp(operationType);

                await db.SaveChangesAsync();
            }

            foreach (var item in matchingItems)
                item.SetOperTyp(operationType);

            UpdateAutLists(DataItems);
            return matchingItems.Count;
        }

        public static async Task<DataItem> GetDataItem(int id)
        {
            return DataItems.SingleOrDefault(x => x.Id == id);
        }

        public static async Task<Receipt?> GetReceiptByDataItemIdAsync(int dataItemId)
        {
            try
            {
                using (var db = new DataItemContext(DbFullPath))
                {
                    return await db.Receipts
                        .Include(r => r.Items)
                        .FirstOrDefaultAsync(r => r.DataItemId == dataItemId);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GetReceiptByDataItemIdAsync Error: {ex}");
                return null;
            }
        }

        /// <summary>
        /// Single-transaction receipt replace (W2-16): remove-old + add-new in
        /// one SaveChanges; on failure the OLD receipt remains intact.
        /// </summary>
        public static async Task<bool> SaveReceiptAsync(Receipt receipt)
        {
            try
            {
                using (var db = new DataItemContext(DbFullPath))
                {
                    await Infrastructure.DatabaseMigrator.MigrateAsync(DbFullPath);
                    var existingReceipt = await db.Receipts
                        .Include(r => r.Items)
                        .FirstOrDefaultAsync(r => r.DataItemId == receipt.DataItemId);

                    if (existingReceipt != null)
                    {
                        if (existingReceipt.Items != null)
                            db.RemoveRange(existingReceipt.Items);
                        db.Receipts.Remove(existingReceipt);
                    }

                    receipt.Id = 0;
                    await db.Receipts.AddAsync(receipt);
                    await db.SaveChangesAsync();
                }

                DiagnosticsRuntime.Current?.LogInfo("Db.ReceiptSaved", "Receipt saved",
                    new Dictionary<string, object?> { ["dataItemId"] = receipt.DataItemId });
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SaveReceiptAsync Error: {ex}");
                DiagnosticsRuntime.Current?.LogError("Db.ReceiptSaveFailed", ex, "Failed to save receipt",
                    new Dictionary<string, object?> { ["dataItemId"] = receipt.DataItemId });
                return false;
            }
        }

        public static List<DataItem> GetPayments(List<DataItem> dataItems)
        {
            MccConfigurationManager mccManager = MccConfigurationManager.ConfigManager;
            var codes = mccManager.MccConfigurationFromJson;
            var sdf = dataItems.Where(x => x.OperacionTyp == OperacionTyps.OPLATA).Select(x => x.MccDeskription = codes.Keys.Contains(x.MCC) ? codes[x.MCC] : null).ToList();
            ////return dataItems.Where(x => x.OperacionTyp == OperacionTyps.OPLATA).ToList();
            return dataItems.Where(x => x.OperacionTyp == OperacionTyps.OPLATA).ToList();
        }
        public static List<DataItem> GetDeposits(List<DataItem> dataItems)
        {
            return dataItems.Where(x => x.OperacionTyp == OperacionTyps.ZACHISLENIE).ToList();
        }
        public static List<DataItem> GetCashs(List<DataItem> dataItems)
        {
            return dataItems.Where(x => x.OperacionTyp == OperacionTyps.NALICHNYE).ToList();
        }
        public static List<DataItem> GetUnreachable(List<DataItem> dataItems)
        {
            return dataItems?.Where(x => x.OperacionTyp == OperacionTyps.UNREACHABLE).ToList();
        }
        public static List<string> GetTags()
        {
            Dictionary<string, int> tagsWithMass = new Dictionary<string, int>();
            var subTtags = DatesRepositorio.DataItems.Select(x => x.Title).OfType<String>().Where(x => x != "").Select(x => x.Split(" "));
            foreach (var tags in subTtags)
            {
                foreach (var tag in tags)
                {
                    if (!tagsWithMass.TryAdd(tag, 1))
                        tagsWithMass[tag]++;
                }
            }
            return tagsWithMass.OrderBy(x => x.Value).Reverse().Select(x => x.Key).ToList();
        }



        /// <summary>
        /// Физическое удаление файла базы данных. 
        /// Используется ТОЛЬКО для исправления критической ошибки коррупции 'database disk image is malformed'.
        /// </summary>
        public static bool HardResetDatabase()
        {
            try
            {
                // CRITICAL: Release all pooled SQLite connections first.
                // Without this, File.Delete() fails with "file in use" even after Dispose().
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

                // W2-15: rename to a recoverable .corrupt-<ts> sibling instead
                // of deleting — the old file may still be salvageable.
                var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                foreach (var path in new[] { DbFullPath, DbFullPath + "-wal", DbFullPath + "-shm", DbFullPath + "-journal" })
                {
                    if (File.Exists(path))
                    {
                        var suffix = path.Substring(DbFullPath.Length);
                        File.Move(path, $"{DbFullPath}.corrupt-{stamp}{suffix}");
                    }
                }
                
                DataItems.Clear();
                Payments.Clear();
                Deposits.Clear();
                Cashs.Clear();
                Unreachable.Clear();
                UpdateAutLists(new List<DataItem>());
                
                DiagnosticsRuntime.Current?.LogWarning("Db.HardReset", "Database file was hard-reset");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"HardResetDatabase Error: {ex}");
                DiagnosticsRuntime.Current?.LogError("Db.HardResetFailed", ex, "Database hard reset failed");
                return false;
            }
        }
        #region Filter
        public static MFilter MFilter
        {
            get
            {
                MFilter mFilter = new MFilter(DataItems);
                mFilter.FiltredClose += MFilter_Filtred;
                return mFilter;
            }
        }
        private static void MFilter_Filtred(object sender)
        {
            UpdateAutLists(((MFilter)sender).OutDataItems);
        }

        public static void SearchDuplicate()
        {
            DuplicatesSearcher searcher = new DuplicatesSearcher(DatesRepositorio.DataItems);
            var duplicates = searcher.SearcDuplicates();
            //UpdateAutLists(duplicates);

            UpdateItemsViews(duplicates);
        }

        public static void ClearDuplicateFlags()
        {
            DataItems.ForEach(x => x.IsPotentialDuplicate = false);
            UpdateItemsViews(DataItems);
        }
        #endregion
    }
}