using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.UI.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FinAiFeature.Tests;

public class ObligationServiceTests
{
    [Fact]
    public async Task Migration_CreatesObligationTablesFromExistingDatabase()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        try
        {
            await using var db = new DataItemContext(databasePath);
            await db.Database.EnsureCreatedAsync();
            await db.Database.ExecuteSqlRawAsync(
                "DROP TABLE \"DebtPayments\"; DROP TABLE \"DebtInstallments\"; DROP TABLE \"DebtObligations\";");
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL);");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" VALUES " +
                "('20220816143004_UnreachableText', '9.0.0'), " +
                "('20260104170053_AddIndices', '9.0.0'), " +
                "('20260113183533_AddReceiptsTable', '9.0.0'), " +
                "('20260114191500_AddPendingQrCode', '9.0.0');");

            await db.Database.MigrateAsync();

            (await db.DebtObligations.CountAsync()).Should().Be(0);
            (await db.DebtInstallments.CountAsync()).Should().Be(0);
            (await db.DebtPayments.CountAsync()).Should().Be(0);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task RecordPayment_RecastsFuturePaymentsAfterEarlyPrincipalPayment()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new DataItemContext(databasePath))
                await db.Database.EnsureCreatedAsync();

            var service = new ObligationService(databasePath);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "Test credit",
                Type = ObligationType.Credit,
                Direction = ObligationDirection.IRepay,
                Currency = "BYN",
                PrincipalAmount = 1_200m,
                AnnualInterestRate = 12m,
                RepaymentMethod = RepaymentMethod.Annuity,
                StartDate = new DateTime(2026, 1, 1),
                FirstPaymentDate = new DateTime(2026, 2, 1),
                TermMonths = 12
            });

            var obligation = (await service.GetAllAsync()).Single();
            var firstInstallment = obligation.Installments.OrderBy(x => x.Number).First();
            await service.RecordPaymentAsync(id, firstInstallment.Id, 50m, 100m, new DateTime(2026, 2, 1));

            var updated = (await service.GetAllAsync()).Single();
            updated.OutstandingPrincipal.Should().Be(1_062m);
            updated.Installments.Should().HaveCount(12);
            updated.Installments.Single(x => x.Number == 1).RemainingAmount.Should().Be(0);
            updated.Installments.Single(x => x.Number == 2).Amount.Should().BeLessThan(
                obligation.Installments.Single(x => x.Number == 2).Amount);
            updated.Payments.Should().ContainSingle()
                .Which.Should().Match<DebtPayment>(payment =>
                    payment.Amount == 150m &&
                    payment.PrincipalAmount == 138m &&
                    payment.InterestAmount == 12m);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task FlexiblePayment_ReducesPrincipalWithoutCreatingSchedule()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new DataItemContext(databasePath))
                await db.Database.EnsureCreatedAsync();

            var service = new ObligationService(databasePath);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "Personal loan",
                Type = ObligationType.PersonalDebt,
                Direction = ObligationDirection.IRepay,
                Currency = null,
                PrincipalAmount = 500m,
                AnnualInterestRate = 0m,
                RepaymentMethod = RepaymentMethod.Flexible,
                StartDate = new DateTime(2026, 1, 1),
                FlexibleDueDate = new DateTime(2026, 12, 1)
            });

            await service.RecordPaymentAsync(id, null, 125m, paidAt: new DateTime(2026, 2, 1));

            var updated = (await service.GetAllAsync()).Single();
            updated.Installments.Should().BeEmpty();
            updated.OutstandingPrincipal.Should().Be(375m);
            updated.Payments.Should().ContainSingle().Which.PrincipalAmount.Should().Be(125m);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task UpdateAsync_ChangesMetadataButPreservesScheduleAfterPayments()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new DataItemContext(databasePath))
                await db.Database.EnsureCreatedAsync();

            var service = new ObligationService(databasePath);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "Original name",
                Type = ObligationType.Credit,
                Direction = ObligationDirection.IRepay,
                Currency = "BYN",
                PrincipalAmount = 1_200m,
                AnnualInterestRate = 12m,
                RepaymentMethod = RepaymentMethod.Annuity,
                StartDate = new DateTime(2026, 1, 1),
                FirstPaymentDate = new DateTime(2026, 2, 1),
                TermMonths = 12
            });

            var beforePayment = (await service.GetAllAsync()).Single();
            await service.RecordPaymentAsync(
                id,
                beforePayment.Installments.OrderBy(x => x.Number).First().Id,
                beforePayment.Installments.OrderBy(x => x.Number).First().RemainingAmount,
                paidAt: new DateTime(2026, 2, 1));
            var afterPayment = (await service.GetAllAsync()).Single();
            var originalInstallments = afterPayment.Installments
                .OrderBy(x => x.Number)
                .Select(x => (x.Id, x.PrincipalAmount, x.InterestAmount, x.PaidPrincipal, x.PaidInterest))
                .ToArray();

            await service.UpdateAsync(new DebtObligation
            {
                Id = id,
                Name = "Updated name",
                Type = ObligationType.Installment,
                Direction = ObligationDirection.IRepay,
                Currency = "USD",
                PrincipalAmount = 9_999m,
                AnnualInterestRate = 99m,
                RepaymentMethod = RepaymentMethod.Annuity,
                StartDate = new DateTime(2026, 1, 1),
                FirstPaymentDate = new DateTime(2026, 2, 1),
                TermMonths = 1,
                Notes = "Updated note"
            });

            var updated = (await service.GetAllAsync()).Single();
            updated.Name.Should().Be("Updated name");
            updated.Type.Should().Be(ObligationType.Installment);
            updated.Currency.Should().Be("USD");
            updated.PrincipalAmount.Should().Be(1_200m);
            updated.AnnualInterestRate.Should().Be(12m);
            updated.TermMonths.Should().Be(12);
            updated.Notes.Should().Be("Updated note");
            updated.Installments
                .OrderBy(x => x.Number)
                .Select(x => (x.Id, x.PrincipalAmount, x.InterestAmount, x.PaidPrincipal, x.PaidInterest))
                .Should()
                .Equal(originalInstallments);
            updated.Payments.Should().ContainSingle();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task UpdateAsync_RebuildsScheduleWhenThereAreNoPayments()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new DataItemContext(databasePath))
                await db.Database.EnsureCreatedAsync();

            var service = new ObligationService(databasePath);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "Personal loan",
                Type = ObligationType.PersonalDebt,
                Direction = ObligationDirection.IRepay,
                PrincipalAmount = 500m,
                AnnualInterestRate = 0m,
                RepaymentMethod = RepaymentMethod.Annuity,
                StartDate = new DateTime(2026, 1, 1),
                FirstPaymentDate = new DateTime(2026, 2, 1),
                TermMonths = 5
            });

            await service.UpdateAsync(new DebtObligation
            {
                Id = id,
                Name = "Revised loan",
                Type = ObligationType.Credit,
                Direction = ObligationDirection.IRepay,
                PrincipalAmount = 800m,
                AnnualInterestRate = 0m,
                RepaymentMethod = RepaymentMethod.Differentiated,
                StartDate = new DateTime(2026, 1, 1),
                FirstPaymentDate = new DateTime(2026, 3, 1),
                TermMonths = 4
            });

            var updated = (await service.GetAllAsync()).Single();
            updated.PrincipalAmount.Should().Be(800m);
            updated.RepaymentMethod.Should().Be(RepaymentMethod.Differentiated);
            updated.Installments.Should().HaveCount(4);
            updated.Installments.Select(x => x.DueDate).Should().OnlyContain(date => date.Month >= 3);
            updated.OutstandingPrincipal.Should().Be(800m);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }
}
