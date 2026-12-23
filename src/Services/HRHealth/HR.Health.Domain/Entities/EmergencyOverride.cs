using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

/// <summary>
/// PLAN-78 (P-5, D-TBH-3): the emergency override of an urgent fitness recommendation issued on a record with no active consent — one per
/// recommendation, saved in the recommendation's save, with its reason, who used it and when, and the deadline of its review by a second
/// clinician (<c>HrHealth:EmergencyOverride:ReviewHours</c>, 72, after it). The review is written once: who, when, its outcome and a note
/// (required for an objection). An objection is recorded and shown; it withdraws nothing by itself.
/// </summary>
[Display(Name = "التجاوز الطارئ")]
public class EmergencyOverride : BaseEntity
{
    public const int ReasonMaxLength = 1000;
    public const int NameMaxLength = 200;

    public Guid RecommendationId { get; set; }

    public Guid EmployeeId { get; set; }

    [Display(Name = "سبب التجاوز")]
    [MaxLength(ReasonMaxLength)]
    [AuditRedact]
    public string Reason { get; set; } = string.Empty;

    public Guid? UsedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? UsedByName { get; set; }

    public DateTime UsedAt { get; set; }

    [Display(Name = "مهلة المراجعة")]
    public DateTime ReviewDueAt { get; set; }

    public Guid? ReviewedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? ReviewedByName { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [Display(Name = "نتيجة المراجعة")]
    public EmergencyOverrideOutcome? ReviewOutcome { get; set; }

    [Display(Name = "ملاحظة المراجعة")]
    [MaxLength(ReasonMaxLength)]
    [AuditRedact]
    public string? ReviewNote { get; set; }

    public MedicalRecommendation? Recommendation { get; set; }
}
