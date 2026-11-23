using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EfcToXamarinAndroid.Core;

public class DebtPayment
{
    [Key]
    public int Id { get; set; }

    public int DebtObligationId { get; set; }
    public DebtObligation DebtObligation { get; set; } = null!;

    public int? DebtInstallmentId { get; set; }
    public DebtInstallment? DebtInstallment { get; set; }

    public DateTime PaidAt { get; set; }
    public decimal Amount { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

}
