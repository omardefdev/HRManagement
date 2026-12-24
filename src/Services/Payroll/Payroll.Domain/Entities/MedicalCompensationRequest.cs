using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-78 (P-9, D-78-2): a medical compensation request — opened by a medical committee's approved decision of compensation, one per
/// agency and decision, with the decision's explicit amount and legal reference. Payroll reads no amount from a text, a default or a
/// recommendation. Payroll's approver approves it, and its approval writes the one approved adjustment the first regular run that covers
/// the employee takes; or rejects it with a note. A revision cancels it, or marks it «يحتاج قراراً» when a run holds its adjustment (P-10).
/// </summary>
[Display(Name = "طلب تعويض طبي")]
public class MedicalCompensationRequest : BaseEntity
{
    public const int NoteMaxLength = 500;
    public const int NameMaxLength = 200;
    public const int LegalReferenceMaxLength = 200;

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    /// <summary>The approved committee report's id.</summary>
    [Display(Name = "القرار الطبي")]
    public Guid DecisionId { get; set; }

    /// <summary>The decision's explicit amount (zero only on a request a revision wrote before its decision arrived).</summary>
    [Display(Name = "المبلغ")]
    public decimal Amount { get; set; }

    [Display(Name = "السند القانوني")]
    [MaxLength(LegalReferenceMaxLength)]
    public string? LegalReference { get; set; }

    [Display(Name = "تاريخ القرار")]
    public DateOnly DecisionDay { get; set; }

    [Display(Name = "الحالة")]
    public MedicalCompensationStatus Status { get; set; } = MedicalCompensationStatus.Pending;

    public Guid? DecidedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? DecidedByName { get; set; }

    public DateTime? DecidedAt { get; set; }

    [Display(Name = "ملاحظة القرار")]
    [MaxLength(NoteMaxLength)]
    public string? DecisionNote { get; set; }

    /// <summary>The approved adjustment its approval wrote.</summary>
    public Guid? AdjustmentId { get; set; }

    [Display(Name = "سبب الإلغاء")]
    [MaxLength(NoteMaxLength)]
    public string? CancellationReason { get; set; }

    [Display(Name = "يحتاج قراراً")]
    public bool NeedsDecision { get; set; }

    [MaxLength(NoteMaxLength)]
    public string? NeedsDecisionNote { get; set; }
}
