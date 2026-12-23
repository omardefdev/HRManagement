using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "تقرير اللجنة الطبية")]
public class MedicalCommitteeReport : AuditableEntity
{
    [Display(Name = "الملف الطبي")]
    public Guid MedicalRecordId { get; set; }

    [Required]
    [Display(Name = "تاريخ الانعقاد")]
    public DateOnly CommitteeDate { get; set; }

    [Display(Name = "النتائج")]
    [AuditRedact]
    public string? Findings { get; set; }

    [Display(Name = "التوصية")]
    public MedicalCommitteeRecommendation Recommendation { get; set; }

    [Display(Name = "صادر عن")]
    public string? IssuedBy { get; set; }

    [Display(Name = "المستندات")]
    public string? RelatedDocuments { get; set; }

    // ---- PLAN-78 (P-7, P-10): the committee, the quorum, the director's approval, and the revision. Every column is nullable or has a
    // database default, so the previous release still works after a rollback.

    public const int NameMaxLength = 200;
    public const int ReasonMaxLength = 500;
    public const int LegalReferenceMaxLength = 200;

    /// <summary>The committee that sat. Null only for a report from before PLAN-78.</summary>
    public Guid? CommitteeId { get; set; }

    /// <summary>Its maker (the token's subject); <see cref="IssuedBy"/> keeps his name.</summary>
    public Guid? MakerId { get; set; }

    [Display(Name = "الحالة")]
    public MedicalCommitteeReportStatus Status { get; set; } = MedicalCommitteeReportStatus.Draft;

    /// <summary>A retirement's effective day.</summary>
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>Limited duties and desk work: their first day.</summary>
    [Display(Name = "أول يوم")]
    public DateOnly? DutyFirstDay { get; set; }

    /// <summary>Limited duties and desk work: an optional review day after the first.</summary>
    [Display(Name = "يوم المراجعة")]
    public DateOnly? DutyReviewDay { get; set; }

    /// <summary>A compensation's explicit amount (above zero): Payroll reads no amount from anywhere else.</summary>
    [Display(Name = "مبلغ التعويض")]
    public decimal? CompensationAmount { get; set; }

    /// <summary>A compensation's legal reference.</summary>
    [Display(Name = "السند القانوني")]
    [MaxLength(LegalReferenceMaxLength)]
    public string? CompensationLegalReference { get; set; }

    public DateTime? SessionClosedAt { get; set; }

    public Guid? SessionClosedBy { get; set; }

    public Guid? DecidedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? DecidedByName { get; set; }

    public DateTime? DecidedAt { get; set; }

    [Display(Name = "سبب الرفض")]
    [MaxLength(ReasonMaxLength)]
    [AuditRedact]
    public string? RejectionReason { get; set; }

    /// <summary>A revision names the approved report it revises (P-10), with its reason.</summary>
    public Guid? RevisesReportId { get; set; }

    [Display(Name = "سبب المراجعة")]
    [MaxLength(ReasonMaxLength)]
    [AuditRedact]
    public string? RevisionReason { get; set; }

    /// <summary>On the original: the approved revision that revised it, and when.</summary>
    public Guid? RevisedByReportId { get; set; }

    public DateTime? RevisedAt { get; set; }

    /// <summary>A report from before PLAN-78 («صدر قبل حوكمة اللجنة»): approved, with no committee and no approver.</summary>
    public bool IssuedBeforeGovernance { get; set; }

    public ICollection<MedicalCommitteeAttendance> Attendance { get; set; } = new List<MedicalCommitteeAttendance>();

    /// <summary>
    /// The navigation is nullable (PLAN-61): a non-nullable one made MVC require a posted «MedicalRecord» on Create, so the committee's form
    /// never saved. The relationship stays required through the non-nullable <see cref="MedicalRecordId"/>.
    /// </summary>
    public MedicalRecord? MedicalRecord { get; set; }
    public ICollection<MedicalRecommendation> Recommendations { get; set; } = new List<MedicalRecommendation>();
}
