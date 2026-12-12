using System;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace EfcToXamarinAndroid.Core
{
    public class DataItemContext : DbContext
    {
        public DbSet<DataItem>? Cats { get; set; }
        public DbSet<Receipt>? Receipts { get; set; }
        public DbSet<ReceiptItem>? ReceiptItems { get; set; }
        public DbSet<DebtObligation> DebtObligations => Set<DebtObligation>();
        public DbSet<DebtInstallment> DebtInstallments => Set<DebtInstallment>();
        public DbSet<DebtPayment> DebtPayments => Set<DebtPayment>();

        private string DatabasePath { get; set; }

        public DataItemContext(string databasePath)
        {
            DatabasePath = databasePath;
            // ApplyManualMigrations() removed - now using standard migrations
        }

        // Manual migrations removed


        // Конструктор для создания миграций (используется EF Core Tools)
        public DataItemContext()
        {
            DatabasePath = "migration_dummy.db";
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DataItem>()
                .HasIndex(x => x.Date);

            modelBuilder.Entity<DataItem>()
                .HasIndex(x => x.OperacionTyp);

            modelBuilder.Entity<DebtObligation>()
                .HasMany(x => x.Installments)
                .WithOne(x => x.DebtObligation)
                .HasForeignKey(x => x.DebtObligationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<DebtObligation>()
                .HasMany(x => x.Payments)
                .WithOne(x => x.DebtObligation)
                .HasForeignKey(x => x.DebtObligationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<DebtInstallment>()
                .HasMany<DebtPayment>()
                .WithOne(x => x.DebtInstallment)
                .HasForeignKey(x => x.DebtInstallmentId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<DebtInstallment>()
                .HasIndex(x => new { x.DebtObligationId, x.Number })
                .IsUnique();

            modelBuilder.Entity<DebtInstallment>()
                .HasIndex(x => x.DueDate);

            modelBuilder.Entity<DebtPayment>()
                .HasIndex(x => new { x.DebtObligationId, x.PaidAt });

            modelBuilder.Entity<DebtPayment>()
                .HasOne(x => x.Transaction)
                .WithMany()
                .HasForeignKey(x => x.TransactionId)
                .OnDelete(DeleteBehavior.SetNull);
        }
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder
                .UseSqlite($"Filename={DatabasePath}")
                // Hand-written migrations (SQLite limits) lag the EF9 snapshot;
                // schema healing in DatabaseMigrator owns convergence.
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        }
    }
}
