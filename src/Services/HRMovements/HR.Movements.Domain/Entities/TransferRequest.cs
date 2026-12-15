using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;

namespace HR.Movements.Domain.Entities;

[Display(Name = "طلب النقل")]
public class TransferRequest : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "الوحدة المصدر")]
    public Guid FromOrgUnitId { get; set; }

    [Required]
    [Display(Name = "الوحدة المقصد")]
    public Guid ToOrgUnitId { get; set; }

    [Display(Name = "طالب النقل")]
    public Guid? RequestedBy { get; set; }

    [Required]
    [Display(Name = "تاريخ الطلب")]
    public DateOnly RequestDate { get; set; }

    [Display(Name = "السبب")]
    public string? Reason { get; set; }

    [Display(Name = "الحالة")]
    public ApprovalStatus Status { get; set; }

    [Display(Name = "المعتمد")]
    public Guid? ApprovedBy { get; set; }

    [Display(Name = "تاريخ الموافقة")]
    public DateOnly? ApprovedDate { get; set; }

    /// <summary>FUN-003: planned effective date — saga must not start before this day.</summary>
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public ICollection<MovementExecutionRecord> ExecutionRecords { get; set; } = [];
    public ICollection<TransferApproval> Approvals { get; set; } = [];
    public ICollection<TransferFinancialImpact> FinancialImpacts { get; set; } = [];

    /// <summary>SYR-008: snapshot of employee regime at request time.</summary>
    [MaxLength(50)]
    public string? SourceLegalRegimeId { get; set; }

    /// <summary>SYR-008: target regime when cross-regime transfer.</summary>
    [MaxLength(50)]
    public string? TargetLegalRegimeId { get; set; }

    [MaxLength(200)]
    public string? TransitionDecisionRef { get; set; }

    [MaxLength(100)]
    public string? ConditionCode { get; set; }

    [MaxLength(1000)]
    public string? ConflictNotes { get; set; }

    /// <summary>
    /// PLAN-73 (P-8, D-MOV-5): the pay grade the transfer moves the employee to; empty means «the same grade». Recorded by the one who
    /// records the request, seen by the approver, changed only while the request is pending. Payroll computes the pay effect from it.
    /// </summary>
    [MaxLength(PayEstimateCodeMaxLength)]
    [Display(Name = "الدرجة المطلوبة")]
    public string? TargetPayGradeCode { get; set; }

    // PLAN-73 (P-8): Payroll's estimate, read again inside the approval and stored with it; compared by Payroll at the execution.
    public const int PayEstimateCodeMaxLength = 50;

    [MaxLength(PayEstimateCodeMaxLength)]
    [Display(Name = "الدرجة الحالية (التقدير)")]
    public string? PayEstimateCurrentGradeCode { get; set; }

    [Display(Name = "الراتب الحالي (التقدير)")]
    public decimal? PayEstimateCurrentBase { get; set; }

    [MaxLength(PayEstimateCodeMaxLength)]
    [Display(Name = "الدرجة الجديدة (التقدير)")]
    public string? PayEstimateNewGradeCode { get; set; }

    [Display(Name = "الراتب الجديد (التقدير)")]
    public decimal? PayEstimateNewBase { get; set; }

    [Display(Name = "الفرق (التقدير)")]
    public decimal? PayEstimateDifference { get; set; }

    [Display(Name = "يسري من (التقدير)")]
    public DateOnly? PayEstimateStartsFrom { get; set; }

    [Display(Name = "فرق رجعي معلّق (التقدير)")]
    public decimal? PayEstimatePendingAmount { get; set; }

    [Display(Name = "يتجاوز شهراً مسوّى (التقدير)")]
    public bool PayEstimateSkipsSettledMonth { get; set; }

    [Display(Name = "وقت التقدير المعتمد")]
    public DateTime? PayEstimatedAt { get; set; }
}
