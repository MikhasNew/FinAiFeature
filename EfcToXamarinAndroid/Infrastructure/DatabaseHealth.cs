using System;
using Microsoft.Data.Sqlite;

namespace EfcToXamarinAndroid.Core.Infrastructure
{
    public enum DatabaseHealthStatus { Ok, Malformed, Busy, Unavailable }

    /// <summary>
    /// Distinguishes a genuinely malformed database from a merely busy/locked
    /// one via PRAGMA integrity_check (W2-15): busy ≠ malformed.
    /// </summary>
    public static class DatabaseHealth
    {
        public static DatabaseHealthStatus CheckIntegrity(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
                return DatabaseHealthStatus.Unavailable;

            try
            {
                using var conn = new SqliteConnection($"Filename={path};Default Timeout=2;Pooling=False");
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA integrity_check;";
                var result = cmd.ExecuteScalar()?.ToString();
                return result == "ok" ? DatabaseHealthStatus.Ok : DatabaseHealthStatus.Malformed;
            }
            catch (SqliteException ex) when (IsBusy(ex))
            {
                return DatabaseHealthStatus.Busy;
            }
            catch (SqliteException)
            {
                return DatabaseHealthStatus.Malformed;
            }
            catch
            {
                return DatabaseHealthStatus.Unavailable;
            }
        }

        private static bool IsBusy(SqliteException ex) => LooksBusy(ex.SqliteErrorCode, ex.Message);

        /// <summary>Busy/locked classification (unit-testable; SQLITE_BUSY=5, SQLITE_LOCKED=6).</summary>
        internal static bool LooksBusy(int? sqliteErrorCode, string? message)
            => sqliteErrorCode is 5 or 6
               || (message?.Contains("busy", StringComparison.OrdinalIgnoreCase) ?? false)
               || (message?.Contains("locked", StringComparison.OrdinalIgnoreCase) ?? false);
    }
}
