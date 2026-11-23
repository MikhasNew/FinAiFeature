using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

namespace EfcToXamarinAndroid.Core;

public class DebtObligation
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    public ObligationType Type { get; set; }
    public ObligationDirection Direction { get; set; }

    [MaxLength(3)]
    public string? Currency { get; set; }

    public decimal PrincipalAmount { get; set; }
    public decimal AnnualInterestRate { get; set; }
    public RepaymentMethod RepaymentMethod { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? FirstPaymentDate { get; set; }
    public int? TermMonths { get; set; }
    public DateTime? FlexibleDueDate { get; set; }
    public string? Notes { get; set; }
    public bool IsArchived { get; set; }

    public List<DebtInstallment> Installments { get; set; } = new();
    public List<DebtPayment> Payments { get; set; } = new();

    [NotMapped]
    public decimal OutstandingPrincipal
    {
        get
        {
            if (Installments.Count > 0)
                return Math.Max(0, Installments.Sum(x => x.PrincipalAmount - x.PaidPrincipal));

            return Math.Max(0, PrincipalAmount - Payments.Sum(x => x.PrincipalAmount));
        }
    }

    [NotMapped]
    public decimal OutstandingInterest =>
        Math.Max(0, Installments.Sum(x => x.InterestAmount - x.PaidInterest));

    [NotMapped]
    public decimal OutstandingAmount => OutstandingPrincipal + OutstandingInterest;

    [NotMapped]
    public DebtInstallment? NextUnpaidInstallment =>
        Installments
            .Where(x => x.RemainingAmount > 0)
            .OrderBy(x => x.DueDate)
            .FirstOrDefault();
}
