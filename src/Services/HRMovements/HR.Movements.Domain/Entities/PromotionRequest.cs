using System.ComponentModel.DataAnnotations;
using HR.Movements.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Movements.Domain.Entities;

[Display(Name = "طلب الترفيع")]
public class PromotionRequest : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "نظام الخدمة")]
    [MaxLength(50)]
    public string? SourceLegalRegimeId { get; set; }

    [Display(Name = "من درجة")]
    public int FromGrade { get; set; }

    [Display(Name = "إلى درجة")]
    public int ToGrade { get; set; }

    [Display(Name = "من مرتبة")]
    public int FromStep { get; set; }

    [Display(Name = "إلى مرتبة")]
    public int ToStep { get; set; }

    [Required(ErrorMessage = "مرجع القرار مطلوب")]
    [Display(Name = "مرجع القرار")]
    [MaxLength(200)]
    public string TransitionDecisionRef { get; set; } = string.Empty;

    [Required]
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    [Display(Name = "الحالة")]
    public PromotionRequestStatus Status { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public Guid? RequestedBy { get; set; }

    public ICollection<MovementExecutionRecord> ExecutionRecords { get; set; } = [];

    // PLAN-74 (P-4): the grades by their codes in Payroll's scale. FromGrade/ToGrade/FromStep above are no longer written (an old row keeps
    // what it holds); ToStep stays an optional number with no pay meaning that HR.Core records.
    public const int GradeCodeMaxLength = 50;
    public const int GradeNameMaxLength = 200;
    public const int ReasonMaxLength = 500;

    /// <summary>PLAN-74 (P-4): the employee's grade in Payroll when the request was recorded — read by the server, never posted.</summary>
    [MaxLength(GradeCodeMaxLength)]
    [Display(Name = "الدرجة الحالية")]
    public string? FromGradeCode { get; set; }

    [MaxLength(GradeNameMaxLength)]
    public string? FromGradeNameAr { get; set; }

    /// <summary>PLAN-74 (P-4): the target grade, chosen from the grades Payroll lists as higher.</summary>
    [MaxLength(GradeCodeMaxLength)]
    [Display(Name = "الدرجة المستهدفة")]
    public string? ToGradeCode { get; set; }

    [MaxLength(GradeNameMaxLength)]
    public string? ToGradeNameAr { get; set; }

    /// <summary>PLAN-74 (P-4): a request recorded before this plan carries no grade code and is not approved or executed.</summary>
    public bool CarriesGrades => !string.IsNullOrWhiteSpace(FromGradeCode) && !string.IsNullOrWhiteSpace(ToGradeCode);

    // PLAN-74 (P-8): Payroll's estimate, read again inside the approval and stored with it; Payroll compares it at the execution.
    [MaxLength(GradeCodeMaxLength)]
    public string? PayEstimateCurrentGradeCode { get; set; }

    public decimal? PayEstimateCurrentBase { get; set; }

    [MaxLength(GradeCodeMaxLength)]
    public string? PayEstimateNewGradeCode { get; set; }

    public decimal? PayEstimateNewBase { get; set; }

    public decimal? PayEstimateDifference { get; set; }

    public DateOnly? PayEstimateStartsFrom { get; set; }

    public decimal? PayEstimatePendingAmount { get; set; }

    public bool PayEstimateSkipsSettledMonth { get; set; }

    public DateTime? PayEstimatedAt { get; set; }

    // PLAN-74 (P-6): the funded position held for this request in HR.Core, confirmed or refused through the outbox.
    [Display(Name = "حجز المنصب")]
    public PromotionHoldState HoldState { get; set; }

    public Guid? HeldPositionId { get; set; }

    [MaxLength(GradeCodeMaxLength)]
    [Display(Name = "المنصب المحجوز")]
    public string? HeldPositionCode { get; set; }

    [MaxLength(ReasonMaxLength)]
    public string? HoldRefusal { get; set; }

    public DateTime? HoldUpdatedAt { get; set; }

    // PLAN-74 (P-7): the execution's saga — one attempt at a time; a cancelled attempt leaves the request approved for another.
    /// <summary>The running or last attempt's id: the saga's correlation and Payroll's movement reference (the first attempt is the
    /// request's own id).</summary>
    public Guid? ExecutionId { get; set; }

    public int ExecutionAttempt { get; set; }

    public DateTime? ExecutionRequestedAt { get; set; }

    // PLAN-74 (P-8): what Payroll applied (its IMovementPayEffectApplied), shown on the page — the read model, never a source of pay.
    [MaxLength(30)]
    public string? PayAppliedOutcome { get; set; }

    [MaxLength(GradeCodeMaxLength)]
    public string? PayAppliedGradeCode { get; set; }

    public decimal? PayAppliedBaseBefore { get; set; }

    public decimal? PayAppliedBase { get; set; }

    public DateOnly? PayAppliedFrom { get; set; }

    public decimal? PayAppliedPendingAmount { get; set; }

    public DateOnly? PayAppliedPendingFrom { get; set; }

    public DateOnly? PayAppliedPendingTo { get; set; }

    public Guid? PayAppliedChangeRequestId { get; set; }

    public DateTime? PayAppliedAt { get; set; }

    // PLAN-74 (P-10): who rejected, why and when; who cancelled.
    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب الرفض")]
    public string? RejectionReason { get; set; }

    public Guid? RejectedBy { get; set; }

    public DateTime? RejectedAt { get; set; }

    public Guid? CancelledBy { get; set; }
}
