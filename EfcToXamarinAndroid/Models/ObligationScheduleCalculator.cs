using System;
using System.Collections.Generic;
using System.Linq;

namespace EfcToXamarinAndroid.Core;

public static class ObligationScheduleCalculator
{
    public static IReadOnlyList<DebtInstallment> Build(
        decimal principal,
        decimal annualInterestRate,
        RepaymentMethod method,
        DateTime firstPaymentDate,
        int termMonths,
        int debtObligationId = 0)
    {
        if (principal <= 0)
            throw new ArgumentOutOfRangeException(nameof(principal), "Principal must be greater than zero.");
        if (annualInterestRate < 0)
            throw new ArgumentOutOfRangeException(nameof(annualInterestRate), "Interest rate cannot be negative.");
        if (method == RepaymentMethod.Flexible)
            throw new ArgumentException("A flexible obligation does not have a generated schedule.", nameof(method));
        if (termMonths is < 1 or > 600)
            throw new ArgumentOutOfRangeException(nameof(termMonths), "Term must be between 1 and 600 months.");

        // Extreme inputs (e.g. 6000% × 600 months) overflow decimal growth
        // factors; surface them as validation errors, never raw OverflowException (W2-21).
        try
        {
            _ = decimal.Round((1m + annualInterestRate / 1200m) * principal, 2);
        }
        catch (OverflowException)
        {
            throw new ArgumentException("Schedule inputs are too extreme to calculate.", nameof(annualInterestRate));
        }

        var monthlyRate = annualInterestRate / 1200m;
        var balance = Round(principal);
        var fixedPayment = method == RepaymentMethod.Annuity
            ? CalculateAnnuityPayment(balance, monthlyRate, termMonths)
            : 0;
        var fixedPrincipal = method == RepaymentMethod.Differentiated
            ? Round(balance / termMonths)
            : 0;
        var installments = new List<DebtInstallment>(termMonths);

        for (var index = 0; index < termMonths; index++)
        {
            var interest = Round(balance * monthlyRate);
            var principalPart = method switch
            {
                RepaymentMethod.Annuity when index == termMonths - 1 => balance,
                RepaymentMethod.Annuity => Math.Min(balance, Round(fixedPayment - interest)),
                RepaymentMethod.Differentiated when index == termMonths - 1 => balance,
                RepaymentMethod.Differentiated => Math.Min(balance, fixedPrincipal),
                _ => throw new ArgumentOutOfRangeException(nameof(method))
            };

            principalPart = Math.Max(0, principalPart);
            installments.Add(new DebtInstallment
            {
                DebtObligationId = debtObligationId,
                Number = index + 1,
                DueDate = firstPaymentDate.Date.AddMonths(index),
                PrincipalAmount = principalPart,
                InterestAmount = interest
            });
            balance = Math.Max(0, balance - principalPart);
        }

        return installments;
    }

    public static decimal CalculateAnnuityPayment(decimal principal, decimal monthlyRate, int termMonths)
    {
        if (principal <= 0)
            throw new ArgumentOutOfRangeException(nameof(principal));
        if (monthlyRate < 0)
            throw new ArgumentOutOfRangeException(nameof(monthlyRate));
        if (termMonths is < 1 or > 600)
            throw new ArgumentOutOfRangeException(nameof(termMonths));

        if (monthlyRate == 0)
            return Round(principal / termMonths);

        try
        {
            var growth = (decimal)Math.Pow((double)(1 + monthlyRate), termMonths);
            return Round(principal * monthlyRate * growth / (growth - 1));
        }
        catch (OverflowException)
        {
            throw new ArgumentException("Schedule inputs are too extreme to calculate.", nameof(monthlyRate));
        }
    }

    private static decimal Round(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
