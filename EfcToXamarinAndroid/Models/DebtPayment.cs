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

    /// <summary>Extra-principal portion applied with this payment (recast marker).</summary>
    public decimal ExtraPrincipal { get; set; }

    /// <summary>Optional link to the bank transaction that funded this payment (W2-21).</summary>
    public int? TransactionId { get; set; }
    public DataItem? Transaction { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

}
