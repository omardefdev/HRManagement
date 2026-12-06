using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-64 (§2): a debt on the employee — what a settlement's recoveries exceed its entitlement by, never cut to zero. Recorded only: its
/// collection is wave 2's. A cancelled separation's compensation cancels it with its reason.
/// </summary>
[Display(Name = "ذمة على موظف")]
public class EmployeeReceivable : AuditableEntity
{
    public const int ReasonMaxLength = 500;

    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "التسوية")]
    public Guid EndOfServiceSettlementId { get; set; }

    [Display(Name = "المراجعة")]
    public int Revision { get; set; } = 1;

    [Display(Name = "المبلغ")]
    public decimal Amount { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "السبب")]
    public string Reason { get; set; } = string.Empty;

    [Display(Name = "الحالة")]
    public EmployeeReceivableStatus Status { get; set; } = EmployeeReceivableStatus.Open;

    [Display(Name = "تاريخ الإلغاء")]
    public DateTime? CancelledAt { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب الإلغاء")]
    public string? CancellationReason { get; set; }
}
