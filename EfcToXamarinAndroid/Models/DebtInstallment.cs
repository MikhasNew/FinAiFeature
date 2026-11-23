using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EfcToXamarinAndroid.Core;

public class DebtInstallment
{
    [Key]
    public int Id { get; set; }

    public int DebtObligationId { get; set; }
    public DebtObligation DebtObligation { get; set; } = null!;

    public int Number { get; set; }
    public DateTime DueDate { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal PaidPrincipal { get; set; }
    public decimal PaidInterest { get; set; }

    [NotMapped]
    public decimal Amount => PrincipalAmount + InterestAmount;

    [NotMapped]
    public decimal RemainingAmount =>
        Math.Max(0, PrincipalAmount - PaidPrincipal) + Math.Max(0, InterestAmount - PaidInterest);

    [NotMapped]
    public bool IsPaid => RemainingAmount == 0;
}
