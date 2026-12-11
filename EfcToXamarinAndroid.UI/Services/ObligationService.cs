using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Repository;
using Microsoft.EntityFrameworkCore;

namespace EfcToXamarinAndroid.UI.Services;

public sealed class ObligationService
{
    private readonly string _databasePath;
    private readonly System.Threading.SemaphoreSlim _migrateGate = new(1, 1);
    private bool _migrated;

    public ObligationService(string? databasePath = null)
    {
        _databasePath = databasePath ?? DatesRepositorio.DbFullPath;
    }

    /// <summary>
    /// First-touch migration (W2-17): as the first DB touch on a fresh or
    /// legacy database, migrate/heal before querying — never a raw
    /// "no such table" failure.
    /// </summary>
    private async Task EnsureMigratedAsync(CancellationToken cancellationToken = default)
    {
        if (_migrated) return;
        await _migrateGate.WaitAsync(cancellationToken);
        try
        {
            if (_migrated) return;
            await EfcToXamarinAndroid.Core.Infrastructure.DatabaseMigrator.MigrateAsync(_databasePath);
            _migrated = true;
        }
        finally
        {
            _migrateGate.Release();
        }
    }

    public async Task<List<DebtObligation>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken);
        await using var db = new DataItemContext(_databasePath);
        return await db.DebtObligations
            .AsNoTracking()
            .Include(x => x.Installments)
            .Include(x => x.Payments)
            .Where(x => !x.IsArchived)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> CreateAsync(DebtObligation obligation, CancellationToken cancellationToken = default)
    {
        ValidateObligation(obligation);
        await EnsureMigratedAsync(cancellationToken);

        await using var db = new DataItemContext(_databasePath);
        if (obligation.RepaymentMethod != RepaymentMethod.Flexible)
        {
            obligation.Installments = ObligationScheduleCalculator.Build(
                obligation.PrincipalAmount,
                obligation.AnnualInterestRate,
                obligation.RepaymentMethod,
                obligation.FirstPaymentDate!.Value,
                obligation.TermMonths!.Value).ToList();
        }

        db.DebtObligations.Add(obligation);
        await db.SaveChangesAsync(cancellationToken);
        return obligation.Id;
    }

    public async Task UpdateAsync(DebtObligation edited, CancellationToken cancellationToken = default)
    {
        ValidateObligation(edited);
        await EnsureMigratedAsync(cancellationToken);

        await using var db = new DataItemContext(_databasePath);
        var existing = await db.DebtObligations
            .Include(x => x.Installments)
            .Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == edited.Id, cancellationToken)
            ?? throw new InvalidOperationException("The obligation no longer exists.");

        existing.Name = edited.Name.Trim();
        existing.Type = edited.Type;
        existing.Direction = edited.Direction;
        existing.Currency = edited.Currency;
        existing.Notes = edited.Notes;

        if (existing.Payments.Count == 0)
        {
            existing.PrincipalAmount = edited.PrincipalAmount;
            existing.AnnualInterestRate = edited.AnnualInterestRate;
            existing.RepaymentMethod = edited.RepaymentMethod;
            existing.StartDate = edited.StartDate;
            existing.FirstPaymentDate = edited.FirstPaymentDate;
            existing.TermMonths = edited.TermMonths;
            existing.FlexibleDueDate = edited.FlexibleDueDate;

            db.DebtInstallments.RemoveRange(existing.Installments);
            existing.Installments.Clear();

            if (edited.RepaymentMethod != RepaymentMethod.Flexible)
            {
                existing.Installments = ObligationScheduleCalculator.Build(
                    edited.PrincipalAmount,
                    edited.AnnualInterestRate,
                    edited.RepaymentMethod,
                    edited.FirstPaymentDate!.Value,
                    edited.TermMonths!.Value,
                    existing.Id).ToList();
            }
        }
        else if (existing.RepaymentMethod == RepaymentMethod.Flexible)
        {
            existing.FlexibleDueDate = edited.FlexibleDueDate;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordPaymentAsync(
        int obligationId,
        int? installmentId,
        decimal amount,
        decimal extraPrincipal = 0,
        DateTime? paidAt = null,
        string? note = null,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");
        if (extraPrincipal < 0)
            throw new ArgumentOutOfRangeException(nameof(extraPrincipal), "Extra principal cannot be negative.");
        if (decimal.Round(amount, 2) != amount || decimal.Round(extraPrincipal, 2) != extraPrincipal)
            throw new ArgumentException("Payments must use at most two decimal places.");

        await EnsureMigratedAsync(cancellationToken);
        await using var db = new DataItemContext(_databasePath);
        var obligation = await db.DebtObligations
            .Include(x => x.Installments)
            .Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == obligationId, cancellationToken)
            ?? throw new InvalidOperationException("The obligation no longer exists.");

        DebtInstallment? installment = null;
        decimal paidInterest = 0;
        decimal paidPrincipal;

        if (obligation.RepaymentMethod == RepaymentMethod.Flexible)
        {
            if (installmentId.HasValue)
                throw new ArgumentException("Flexible obligations do not have scheduled installments.", nameof(installmentId));
            if (extraPrincipal != 0)
                throw new ArgumentException("Flexible obligations use the payment amount as principal repayment.", nameof(extraPrincipal));

            paidPrincipal = amount;
            if (paidPrincipal > obligation.OutstandingPrincipal)
                throw new ArgumentOutOfRangeException(nameof(amount), "Payment exceeds the outstanding principal.");
        }
        else
        {
            installment = obligation.Installments.SingleOrDefault(x => x.Id == installmentId)
                ?? throw new ArgumentException("Choose an installment belonging to this obligation.", nameof(installmentId));

            if (amount > installment.RemainingAmount)
                throw new ArgumentOutOfRangeException(nameof(amount), "Scheduled payment exceeds the installment balance.");

            var interestRemaining = Math.Max(0, installment.InterestAmount - installment.PaidInterest);
            paidInterest = Math.Min(amount, interestRemaining);
            paidPrincipal = amount - paidInterest;
            installment.PaidInterest += paidInterest;
            installment.PaidPrincipal += paidPrincipal;
        }

        if (extraPrincipal > 0)
        {
            var allFutureInstallments = installment == null
                ? new List<DebtInstallment>()
                : obligation.Installments
                    .Where(x => x.Number > installment.Number)
                    .OrderBy(x => x.Number)
                    .ToList();
            var futureInstallments = allFutureInstallments
                .Where(x => x.RemainingAmount > 0)
                .ToList();

            if (allFutureInstallments.Any(x => x.PaidPrincipal > 0 || x.PaidInterest > 0) ||
                obligation.Payments.Any(x => x.DebtInstallmentId.HasValue &&
                    allFutureInstallments.Any(i => i.Id == x.DebtInstallmentId.Value)))
            {
                throw new InvalidOperationException("Cannot recalculate the schedule after a future installment has a recorded payment.");
            }

            var currentInstallmentPrincipal = installment == null
                ? 0
                : Math.Max(0, installment.PrincipalAmount - installment.PaidPrincipal);
            var extraAppliedToCurrent = Math.Min(extraPrincipal, currentInstallmentPrincipal);
            if (installment != null)
                installment.PaidPrincipal += extraAppliedToCurrent;

            var extraForFuture = extraPrincipal - extraAppliedToCurrent;
            var futurePrincipalBalance = futureInstallments.Sum(x =>
                Math.Max(0, x.PrincipalAmount - x.PaidPrincipal));
            if (extraForFuture > futurePrincipalBalance)
                throw new ArgumentOutOfRangeException(nameof(extraPrincipal), "Extra payment exceeds the selected and future principal.");

            if (extraForFuture > 0 && futureInstallments.Count > 0)
            {
                var recastBalance = futurePrincipalBalance - extraForFuture;
                db.DebtInstallments.RemoveRange(futureInstallments);

                if (recastBalance > 0)
                {
                    var recast = ObligationScheduleCalculator.Build(
                        recastBalance,
                        obligation.AnnualInterestRate,
                        obligation.RepaymentMethod,
                        futureInstallments[0].DueDate,
                        futureInstallments.Count,
                        obligation.Id);

                    for (var index = 0; index < recast.Count; index++)
                    {
                        recast[index].Number = futureInstallments[0].Number + index;
                        obligation.Installments.Add(recast[index]);
                    }
                }
            }
            else if (extraForFuture > 0)
            {
                throw new InvalidOperationException("No future installments remain to recalculate.");
            }
        }

        obligation.Payments.Add(new DebtPayment
        {
            DebtObligationId = obligation.Id,
            DebtInstallment = installment,
            PaidAt = (paidAt ?? DateTime.Now).ToLocalTime(),
            Amount = amount + extraPrincipal,
            PrincipalAmount = paidPrincipal + extraPrincipal,
            InterestAmount = paidInterest,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void ValidateObligation(DebtObligation obligation)
    {
        ArgumentNullException.ThrowIfNull(obligation);
        if (string.IsNullOrWhiteSpace(obligation.Name))
            throw new ArgumentException("Name is required.", nameof(obligation));
        if (obligation.PrincipalAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(obligation.PrincipalAmount));
        if (obligation.AnnualInterestRate < 0)
            throw new ArgumentOutOfRangeException(nameof(obligation.AnnualInterestRate));
        if (obligation.Currency is { } currency &&
            (currency.Length != 3 || currency.Any(character => !char.IsAsciiLetter(character))))
            throw new ArgumentException("Currency must be an ISO 4217 code.", nameof(obligation));

        if (obligation.RepaymentMethod == RepaymentMethod.Flexible)
        {
            if (obligation.TermMonths.HasValue || obligation.FirstPaymentDate.HasValue)
                throw new ArgumentException("Flexible obligations cannot have an automatically generated schedule.", nameof(obligation));
            return;
        }

        if (!obligation.FirstPaymentDate.HasValue || !obligation.TermMonths.HasValue)
            throw new ArgumentException("A first payment date and term are required for a calculated schedule.", nameof(obligation));
    }
}
