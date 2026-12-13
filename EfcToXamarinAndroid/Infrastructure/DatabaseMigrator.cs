using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace EfcToXamarinAndroid.Core.Infrastructure
{
    /// <summary>
    /// Single migration entry point (W2-17). Heals legacy schemas before EF
    /// migrations run: adds missing columns, creates missing indexes, and
    /// reconciles the migrations history for EnsureCreated-created databases
    /// (tables present, no history). Idempotent.
    /// </summary>
    public static class DatabaseMigrator
    {
        private static readonly (string Table, string Column, string Type)[] ExpectedColumns =
        {
            ("Cats", "UnreachableText", "TEXT NULL"),
            ("Cats", "UnreachableOperacionTyp", "TEXT NULL"),
            ("Cats", "PendingQrCode", "TEXT NULL"),
            ("Cats", "SmsAdress", "TEXT NULL"),
            ("Cats", "Title", "TEXT NULL"),
            ("Cats", "MccDeskription", "TEXT NULL"),
            ("Cats", "Descripton", "TEXT NULL"),
            ("Cats", "DefaultCategoryTyps", "INTEGER NOT NULL DEFAULT 0"),
            ("Cats", "CastomCategoryTyps", "INTEGER NOT NULL DEFAULT 0"),
            ("Receipts", "ReceiptDateString", "TEXT NULL"),
            ("Receipts", "Subject", "TEXT NULL"),
            ("Receipts", "RawData", "TEXT NULL"),
            ("Receipts", "RegNumber", "TEXT NULL"),
            ("Receipts", "CardNumber", "TEXT NULL"),
            ("Receipts", "EripPayerNumber", "TEXT NULL"),
            ("Receipts", "OrderNumber", "TEXT NULL"),
            ("Receipts", "ShopInn", "TEXT NULL"),
            ("Receipts", "Address", "TEXT NULL"),
            ("DebtPayments", "TransactionId", "INTEGER NULL"),
            ("DebtPayments", "ExtraPrincipal", "TEXT NOT NULL DEFAULT 0"),
        };

        private static readonly string[] ExpectedIndexes =
        {
            "CREATE INDEX IF NOT EXISTS IX_Cats_Date ON Cats(Date);",
            "CREATE INDEX IF NOT EXISTS IX_Cats_OperacionTyp ON Cats(OperacionTyp);",
            "CREATE INDEX IF NOT EXISTS IX_DebtInstallments_DebtObligationId_Number ON DebtInstallments(DebtObligationId, Number);",
            "CREATE INDEX IF NOT EXISTS IX_DebtInstallments_DueDate ON DebtInstallments(DueDate);",
            "CREATE INDEX IF NOT EXISTS IX_DebtPayments_DebtObligationId_PaidAt ON DebtPayments(DebtObligationId, PaidAt);",
        };

        private static readonly string[] AllMigrationIds =
        {
            "20220816143004_UnreachableText",
            "20260104170053_AddIndices",
            "20260113183533_AddReceiptsTable",
            "20260114191500_AddPendingQrCode",
            "20261122222000_AddDebtObligations",
        };

        public static async Task MigrateAsync(string databasePath)
        {
            await using var db = new DataItemContext(databasePath);
            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync();
            try
            {
                var catsExists = await TableExistsAsync(conn, "Cats");
                if (catsExists)
                {
                    await HealColumnsAsync(conn);
                    await HealSybCategoryAsync(conn);
                    await HealHistoryAsync(conn);
                }
            }
            finally
            {
                await conn.CloseAsync();
            }

            await db.Database.MigrateAsync();

            // Post-migration: ensure indexes exist even for healed legacy DBs.
            await conn.OpenAsync();
            try
            {
                foreach (var sql in ExpectedIndexes)
                {
                    try
                    {
                        using var cmd = conn.CreateCommand();
                        cmd.CommandText = sql;
                        await cmd.ExecuteNonQueryAsync();
                    }
                    catch { /* table may legitimately be absent on very old DBs pre-migration */ }
                }
                await HealColumnsAsync(conn);
            }
            finally
            {
                await conn.CloseAsync();
            }
        }

        private static async Task HealColumnsAsync(System.Data.Common.DbConnection conn)
        {
            foreach (var (table, column, type) in ExpectedColumns)
            {
                if (!await TableExistsAsync(conn, table)) continue;
                if (await ColumnExistsAsync(conn, table, column)) continue;
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type};";
                await cmd.ExecuteNonQueryAsync();
            }
        }

        /// <summary>The initial migration also creates SybCategory; legacy DBs may lack it.</summary>
        private static async Task HealSybCategoryAsync(System.Data.Common.DbConnection conn)
        {
            if (await TableExistsAsync(conn, "SybCategory")) return;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE IF NOT EXISTS SybCategory (Id INTEGER NOT NULL, Category INTEGER NOT NULL, DataItemId INTEGER NULL, CONSTRAINT PK_SybCategory PRIMARY KEY (Id), CONSTRAINT FK_SybCategory_Cats_DataItemId FOREIGN KEY (DataItemId) REFERENCES Cats(Id) ON DELETE RESTRICT);";
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// Records migrations whose effects are already present (legacy or
        /// EnsureCreated databases have tables but no/partial history), so
        /// MigrateAsync does not try to recreate them. Runs AFTER column
        /// healing, so healed columns count as present.
        /// </summary>
        private static async Task HealHistoryAsync(System.Data.Common.DbConnection conn)
        {
            var hasCats = await TableExistsAsync(conn, "Cats");
            if (!hasCats) return;

            if (!await TableExistsAsync(conn, "__EFMigrationsHistory"))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL);";
                await cmd.ExecuteNonQueryAsync();
            }

            var present = new List<string>();
            if (hasCats) present.Add("20220816143004_UnreachableText");
            if (await IndexExistsAsync(conn, "IX_Cats_Date") || await IndexExistsAsync(conn, "IX_Cats_OperacionTyp"))
                present.Add("20260104170053_AddIndices");
            if (await TableExistsAsync(conn, "Receipts")) present.Add("20260113183533_AddReceiptsTable");
            if (await ColumnExistsAsync(conn, "Cats", "PendingQrCode")) present.Add("20260114191500_AddPendingQrCode");
            if (await TableExistsAsync(conn, "DebtObligations")) present.Add("20261122222000_AddDebtObligations");
            if (await ColumnExistsAsync(conn, "DebtPayments", "TransactionId")) present.Add("20261212120000_AddPaymentTransactionLink");

            foreach (var id in present)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ($id, '8.0.0');";
                var p = cmd.CreateParameter();
                p.ParameterName = "$id";
                p.Value = id;
                cmd.Parameters.Add(p);
                await cmd.ExecuteNonQueryAsync();
            }
        }

        private static async Task<bool> IndexExistsAsync(System.Data.Common.DbConnection conn, string index)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='index' AND name=$name;";
            var p = cmd.CreateParameter();
            p.ParameterName = "$name";
            p.Value = index;
            cmd.Parameters.Add(p);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> TableExistsAsync(System.Data.Common.DbConnection conn, string table)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$name;";
            var p = cmd.CreateParameter();
            p.ParameterName = "$name";
            p.Value = table;
            cmd.Parameters.Add(p);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> ColumnExistsAsync(System.Data.Common.DbConnection conn, string table, string column)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info({table});";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
