using System.ComponentModel.DataAnnotations;
using HR.Movements.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Movements.Domain.Entities;

/// <summary>
/// PLAN-78 (P-8, D-TBH-1): an assignment request opened by a medical committee's approved decision of limited duties or desk work — one per
/// agency and decision. The movements office accepts the assignment, or refuses it with a reason, under HR.Movements' own approval policy:
/// the committee and the director have already decided. Its acceptance records the decision and writes nothing in HR.Core. A revision of
/// the decision cancels a pending request and marks an accepted one «يحتاج قراراً» (P-10).
/// </summary>
[Display(Name = "طلب تكليف طبي")]
public class MedicalDutyAdjustmentRequest : BaseEntity
{
    public const int NoteMaxLength = 500;
    public const int NameMaxLength = 200;

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    /// <summary>The approved committee report's id.</summary>
    [Display(Name = "القرار الطبي")]
    public Guid DecisionId { get; set; }

    [Display(Name = "نوع التكليف")]
    public MedicalDutyKind Kind { get; set; }

    [Display(Name = "أول يوم")]
    public DateOnly FirstDay { get; set; }

    [Display(Name = "يوم المراجعة")]
    public DateOnly? ReviewDay { get; set; }

    [Display(Name = "الحالة")]
    public MedicalDutyAdjustmentStatus Status { get; set; } = MedicalDutyAdjustmentStatus.Pending;

    public Guid? DecidedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? DecidedByName { get; set; }

    public DateTime? DecidedAt { get; set; }

    [Display(Name = "ملاحظة القرار")]
    [MaxLength(NoteMaxLength)]
    public string? DecisionNote { get; set; }

    [Display(Name = "سبب الإلغاء")]
    [MaxLength(NoteMaxLength)]
    public string? CancellationReason { get; set; }

    /// <summary>A revision found the request accepted: a person decides what follows.</summary>
    [Display(Name = "يحتاج قراراً")]
    public bool NeedsDecision { get; set; }

    [MaxLength(NoteMaxLength)]
    public string? NeedsDecisionNote { get; set; }
}
