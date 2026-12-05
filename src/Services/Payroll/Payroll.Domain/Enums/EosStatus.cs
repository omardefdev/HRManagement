using System.ComponentModel.DataAnnotations;

namespace Payroll.Domain.Enums;

/// <summary>
/// The settlement's status, stored as text. PLAN-64 (§3): <c>Draft → Approved → PaymentRequested → Paid</c>; from any status before
/// <c>Paid</c>, <c>OnHold</c> (the clearance, the estate) and back to the stage it held; <c>Cancelled</c> by a cancelled separation's
/// compensation. <c>OnHold</c> and <c>PaymentRequested</c> are appended: a previous release's pages refuse an unknown name.
/// </summary>
public enum EosStatus
{
    [Display(Name = "مسودة")]
    Draft,
    [Display(Name = "معتمد")]
    Approved,
    [Display(Name = "مدفوع")]
    Paid,
    /// <summary>FUN-002: draft voided by separation compensate.</summary>
    [Display(Name = "ملغى")]
    Cancelled,
    /// <summary>PLAN-64: held — the clearance not closed (D-SEP-5), or an estate whose heirs are not known.</summary>
    [Display(Name = "محجوز")]
    OnHold,
    /// <summary>PLAN-64: its payment requested; its batch on PLAN-58's path. <c>Paid</c> only when the batch's settlement is confirmed.</summary>
    [Display(Name = "طُلب صرفه")]
    PaymentRequested
}
