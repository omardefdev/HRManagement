using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-73 (P-4): the pay effect of one movement request, applied once. One row per <c>(TenantId, MovementType, MovementRequestId)</c>
/// under a unique index: the saga's party step claims it before it applies anything, so a redelivered command, a resume after a timeout or
/// a late acknowledgement finds the row and changes nothing more. The change itself is a system change of the salary-change applier
/// (<see cref="ChangeRequestId"/>); this row keeps what it was computed from and what it left, and the compensation's state.
/// </summary>
[Display(Name = "الأثر المالي للحركة")]
public class MovementPayEffect : BaseEntity
{
    public const int ReasonMaxLength = 300;
    public const int CodeMaxLength = 50;

    [Display(Name = "نوع الحركة")]
    public MovementPayEffectKind MovementType { get; set; }

    [Display(Name = "طلب الحركة")]
    public Guid MovementRequestId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    /// <summary>The decision's effective date (an earlier-version message: its execution's day).</summary>
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    /// <summary>The first day the new version of the pay profile holds (P-6); null when nothing changed.</summary>
    [Display(Name = "يسري من")]
    public DateOnly? AppliedFrom { get; set; }

    [Display(Name = "النتيجة")]
    public MovementPayEffectOutcome Outcome { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب عدم التغيير")]
    public string? NoChangeReason { get; set; }

    /// <summary>The applier's change request (source «نقل», reference <c>TransferRequest:{id}</c>).</summary>
    [Display(Name = "طلب تغيير الراتب")]
    public Guid? ChangeRequestId { get; set; }

    /// <summary>The target grade's code the request named (empty: the same grade).</summary>
    [MaxLength(CodeMaxLength)]
    [Display(Name = "الدرجة المطلوبة")]
    public string? TargetGradeCode { get; set; }

    [Display(Name = "ملف الأجر قبل")]
    public Guid? ProfileBeforeId { get; set; }

    [Display(Name = "الدرجة قبل")]
    public Guid? PayGradeBeforeId { get; set; }

    [AuditRedact]
    [Display(Name = "الراتب قبل")]
    public decimal? BaseSalaryBefore { get; set; }

    [Display(Name = "الوحدة قبل")]
    public Guid? OrgUnitBeforeId { get; set; }

    [MaxLength(CodeMaxLength)]
    [Display(Name = "النظام قبل")]
    public string? RegimeCodeBefore { get; set; }

    [Display(Name = "ملف الأجر بعد")]
    public Guid? ProfileAfterId { get; set; }

    [Display(Name = "الدرجة بعد")]
    public Guid? PayGradeAfterId { get; set; }

    [AuditRedact]
    [Display(Name = "الراتب بعد")]
    public decimal? BaseSalaryAfter { get; set; }

    [Display(Name = "الوحدة بعد")]
    public Guid? OrgUnitAfterId { get; set; }

    [MaxLength(CodeMaxLength)]
    [Display(Name = "النظام بعد")]
    public string? RegimeCodeAfter { get; set; }

    /// <summary>D-MOV-8: the difference owed for the days before <see cref="AppliedFrom"/> (a settled month, or the rest of the month of a
    /// decision dated inside it). Recorded, never paid here (PAY-H).</summary>
    [AuditRedact]
    [Display(Name = "فرق رجعي معلّق")]
    public decimal? PendingRetroAmount { get; set; }

    [Display(Name = "الفرق المعلّق من")]
    public DateOnly? PendingFrom { get; set; }

    [Display(Name = "الفرق المعلّق إلى")]
    public DateOnly? PendingTo { get; set; }

    /// <summary>The party command or final event was of an earlier version (no decision date): its amounts were not read.</summary>
    [Display(Name = "رسالة بإصدار سابق")]
    public bool FromEarlierVersion { get; set; }

    [Display(Name = "وقت التنفيذ")]
    public DateTime ExecutedAt { get; set; }

    [Display(Name = "وقت التطبيق")]
    public DateTime? AppliedAt { get; set; }

    [Display(Name = "التعويض")]
    public MovementPayCompensation Compensation { get; set; }

    [Display(Name = "طلب تغيير التعويض")]
    public Guid? CompensationChangeRequestId { get; set; }

    [Display(Name = "وقت التعويض")]
    public DateTime? CompensatedAt { get; set; }

    public bool ChangedPay => Outcome == MovementPayEffectOutcome.Applied;

    /// <summary>The reference of the applier's change request for this movement.</summary>
    public static string ReferenceOf(MovementPayEffectKind kind, Guid requestId) => kind switch
    {
        MovementPayEffectKind.Transfer => $"TransferRequest:{requestId:D}",
        MovementPayEffectKind.Promotion => $"PromotionRequest:{requestId:D}",
        _ => $"SecondmentRequest:{requestId:D}",
    };

    /// <summary>The reference of the compensation's reverse change.</summary>
    public static string CompensationReferenceOf(MovementPayEffectKind kind, Guid requestId) => $"{ReferenceOf(kind, requestId)}:compensate";
}
