using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.UI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinAiFeature.Tests;

public class ObligationsWave2Tests
{
    private static string TempDb() => Path.Combine(Path.GetTempPath(), $"finai-obl-{Guid.NewGuid():N}.db");

    private static void Cleanup(string path)
    {
        SqliteConnection.ClearAllPools();
        try { File.Delete(path); } catch { }
    }

    private static async Task<int> CreateAnnuityAsync(ObligationService service, decimal principal = 1200m, decimal rate = 12m, int term = 12)
        => await service.CreateAsync(new DebtObligation
        {
            Name = "Loan",
            Type = ObligationType.Credit,
            Direction = ObligationDirection.IRepay,
            Currency = "BYN",
            PrincipalAmount = principal,
            AnnualInterestRate = rate,
            RepaymentMethod = RepaymentMethod.Annuity,
            StartDate = new DateTime(2026, 1, 1),
            FirstPaymentDate = new DateTime(2026, 2, 1),
            TermMonths = term
        });

    // ---- overflow → validation error ----

    [Fact]
    public void Schedule_ExtremeRateTerm_ThrowsValidationNotOverflow()
    {
        var act = () => ObligationScheduleCalculator.Build(
            principal: 999999999999m, annualInterestRate: 6000m, RepaymentMethod.Annuity,
            new DateTime(2026, 2, 1), termMonths: 600);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Create_ExtremeInputs_ThrowsValidationError()
    {
        var path = TempDb();
        try
        {
            var service = new ObligationService(path);
            var act = async () => await service.CreateAsync(new DebtObligation
            {
                Name = "Boom", Type = ObligationType.Credit, Direction = ObligationDirection.IRepay,
                PrincipalAmount = 999999999999m, AnnualInterestRate = 6000m,
                RepaymentMethod = RepaymentMethod.Annuity, StartDate = DateTime.Today,
                FirstPaymentDate = new DateTime(2026, 2, 1), TermMonths = 600
            });
            await act.Should().ThrowAsync<ArgumentException>();
        }
        finally { Cleanup(path); }
    }

    // ---- TransactionId link + suggestions ----

    [Fact]
    public async Task RecordPayment_WithTransactionId_PersistsLink_AndSuggestsCandidates()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path))
            {
                await ctx.Database.EnsureCreatedAsync();
                ctx.Cats.Add(new DataItem(OperacionTyps.OPLATA, new DateTime(2026, 2, 1, 10, 0, 0)) { Sum = 106.62m, Descripton = "SHOP" });
                ctx.Cats.Add(new DataItem(OperacionTyps.OPLATA, new DateTime(2026, 2, 20, 10, 0, 0)) { Sum = 106.62m, Descripton = "FAR" });
                await ctx.SaveChangesAsync();
            }

            var service = new ObligationService(path);
            var id = await CreateAnnuityAsync(service);
            var obligation = (await service.GetAllAsync()).Single();
            var first = obligation.Installments.OrderBy(x => x.Number).First();

            var suggestions = await service.SuggestTransactionsAsync(id, first.Amount, new DateTime(2026, 2, 1));
            suggestions.Should().ContainSingle().Which.Descripton.Should().Be("SHOP");

            await service.RecordPaymentAsync(id, first.Id, first.Amount, paidAt: new DateTime(2026, 2, 1), transactionId: suggestions[0].Id);

            var updated = (await service.GetAllAsync()).Single();
            updated.Payments.Single().TransactionId.Should().Be(suggestions[0].Id);

            // already-linked transaction is no longer suggested
            var after = await service.SuggestTransactionsAsync(id, first.Amount, new DateTime(2026, 2, 1));
            after.Should().BeEmpty();
        }
        finally { Cleanup(path); }
    }

    // ---- payment edit/delete/backdate ----

    [Fact]
    public async Task UpdatePayment_BackdateAndAmount_AdjustsInstallment()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path)) await ctx.Database.EnsureCreatedAsync();
            var service = new ObligationService(path);
            var id = await CreateAnnuityAsync(service);
            var obligation = (await service.GetAllAsync()).Single();
            var first = obligation.Installments.OrderBy(x => x.Number).First();
            await service.RecordPaymentAsync(id, first.Id, 50m, paidAt: new DateTime(2026, 2, 10));
            var payment = (await service.GetAllAsync()).Single().Payments.Single();

            await service.UpdatePaymentAsync(payment.Id, 60m, new DateTime(2026, 1, 20));

            var updated = (await service.GetAllAsync()).Single();
            var edited = updated.Payments.Single();
            edited.Amount.Should().Be(60m);
            edited.PaidAt.Date.Should().Be(new DateTime(2026, 1, 20), "backdated via date picker value");
            updated.Installments.Single(x => x.Id == first.Id).PaidInterest.Should().BeLessThanOrEqualTo(first.InterestAmount);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public async Task DeletePayment_ReversesInstallmentAmounts()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path)) await ctx.Database.EnsureCreatedAsync();
            var service = new ObligationService(path);
            var id = await CreateAnnuityAsync(service);
            var obligation = (await service.GetAllAsync()).Single();
            var first = obligation.Installments.OrderBy(x => x.Number).First();
            await service.RecordPaymentAsync(id, first.Id, 50m, paidAt: new DateTime(2026, 2, 1));
            var paymentId = (await service.GetAllAsync()).Single().Payments.Single().Id;

            await service.DeletePaymentAsync(paymentId);

            var updated = (await service.GetAllAsync()).Single();
            updated.Payments.Should().BeEmpty();
            var inst = updated.Installments.Single(x => x.Id == first.Id);
            inst.PaidPrincipal.Should().Be(0);
            inst.PaidInterest.Should().Be(0);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public async Task DeletePayment_WithExtraPrincipal_IsRejectedToProtectRecast()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path)) await ctx.Database.EnsureCreatedAsync();
            var service = new ObligationService(path);
            var id = await CreateAnnuityAsync(service);
            var obligation = (await service.GetAllAsync()).Single();
            var first = obligation.Installments.OrderBy(x => x.Number).First();
            await service.RecordPaymentAsync(id, first.Id, 50m, extraPrincipal: 100m, paidAt: new DateTime(2026, 2, 1));
            var paymentId = (await service.GetAllAsync()).Single().Payments.Single().Id;

            var act = async () => await service.DeletePaymentAsync(paymentId);
            await act.Should().ThrowAsync<InvalidOperationException>();
        }
        finally { Cleanup(path); }
    }

    // ---- reminders ----

    private static DebtObligation ObligationWith(decimal principal, DateTime due, bool flexible = false)
    {
        var o = new DebtObligation
        {
            Id = 1, Name = "L", PrincipalAmount = principal, AnnualInterestRate = 0,
            RepaymentMethod = flexible ? RepaymentMethod.Flexible : RepaymentMethod.Annuity,
            FlexibleDueDate = flexible ? due : null,
            Installments = flexible ? new List<DebtInstallment>() : new List<DebtInstallment>
            {
                new() { Id = 10, Number = 1, DueDate = due, PrincipalAmount = principal, InterestAmount = 0 }
            },
            Payments = new List<DebtPayment>()
        };
        return o;
    }

    [Fact]
    public void Reminder_OverdueInstallment_GetsImmediateCatchUp()
    {
        var now = new DateTime(2026, 2, 10, 15, 0, 0);
        var plans = ObligationReminderCalculator.PlanFor(ObligationWith(1000, new DateTime(2026, 2, 1)), now);
        plans.Should().ContainSingle();
        plans[0].IsOverdueCatchUp.Should().BeTrue();
        plans[0].TriggerAt.Should().Be(now);
    }

    [Fact]
    public void Reminder_DueTodayCreatedAt10_GetsCatchUp()
    {
        var now = new DateTime(2026, 2, 10, 10, 0, 0);
        var plans = ObligationReminderCalculator.PlanFor(ObligationWith(1000, new DateTime(2026, 2, 10)), now);
        plans.Should().ContainSingle(p => p.IsOverdueCatchUp);
    }

    [Fact]
    public void Reminder_FutureDue_SchedulesAdvanceAndDue()
    {
        var now = new DateTime(2026, 2, 1, 8, 0, 0);
        var plans = ObligationReminderCalculator.PlanFor(ObligationWith(1000, new DateTime(2026, 2, 10)), now);
        plans.Should().HaveCount(2);
        plans.Should().OnlyContain(p => !p.IsOverdueCatchUp);
    }

    [Fact]
    public void Reminder_SettledOrArchived_NoPlans()
    {
        var now = new DateTime(2026, 2, 1, 8, 0, 0);
        var settled = ObligationWith(0, new DateTime(2026, 2, 10));
        ObligationReminderCalculator.PlanFor(settled, now).Should().BeEmpty();

        var archived = ObligationWith(1000, new DateTime(2026, 2, 10));
        archived.IsArchived = true;
        ObligationReminderCalculator.PlanFor(archived, now).Should().BeEmpty();
    }

    // ---- lifecycle + default installment ----

    [Fact]
    public void DefaultInstallment_IsEarliestDueUnpaid()
    {
        var o = ObligationWith(1000, new DateTime(2026, 3, 1));
        o.Installments.Add(new DebtInstallment { Id = 11, Number = 2, DueDate = new DateTime(2026, 2, 1), PrincipalAmount = 10 });
        ObligationService.DefaultInstallmentId(o).Should().Be(11);
    }

    [Fact]
    public async Task Archive_SettledObligation_HiddenByDefault_VisibleWhenIncluded()
    {
        var path = TempDb();
        try
        {
            await using (var ctx = new DataItemContext(path)) await ctx.Database.EnsureCreatedAsync();
            var service = new ObligationService(path);
            var id = await service.CreateAsync(new DebtObligation
            {
                Name = "Flex", Type = ObligationType.PersonalDebt, Direction = ObligationDirection.IRepay,
                PrincipalAmount = 100m, AnnualInterestRate = 0, RepaymentMethod = RepaymentMethod.Flexible,
                StartDate = DateTime.Today, FlexibleDueDate = DateTime.Today.AddDays(30)
            });
            await service.RecordPaymentAsync(id, null, 100m, paidAt: DateTime.Today);

            await service.CompleteAsync(id);

            (await service.GetAllAsync()).Should().BeEmpty();
            (await service.GetAllAsync(includeArchived: true)).Should().ContainSingle(x => x.Id == id && x.IsArchived);
        }
        finally { Cleanup(path); }
    }
}
