using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Web.Models;

/// <summary>
/// PLAN-78 (P-5): a single clinician's recommendation — its employee, its type, its details, and, on a record with no active consent, the
/// emergency override with its reason (an urgent fitness recommendation only). Its issue time and its author are the server's.
/// </summary>
public class MedicalRecommendationInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "نوع التوصية")]
    public MedicalRecommendationType RecommendationType { get; set; }

    [Display(Name = "التفاصيل")]
    [MaxLength(4000)]
    public string? Details { get; set; }

    [Display(Name = "تجاوز طارئ: توصية لياقة عاجلة بلا موافقة سارية")]
    public bool EmergencyOverride { get; set; }

    [Display(Name = "سبب التجاوز الطارئ")]
    [MaxLength(HR.Health.Domain.Entities.EmergencyOverride.ReasonMaxLength)]
    public string? OverrideReason { get; set; }
}

/// <summary>PLAN-78 (P-5): an issued recommendation keeps its employee and its type; its edit corrects the details only.</summary>
public class MedicalRecommendationEditInput
{
    [Display(Name = "التفاصيل")]
    [MaxLength(4000)]
    public string? Details { get; set; }
}

/// <summary>PLAN-78 (P-5): the second clinician's review of an override.</summary>
public class EmergencyOverrideReviewInput
{
    [Display(Name = "نتيجة المراجعة")]
    public EmergencyOverrideOutcome Outcome { get; set; }

    [Display(Name = "ملاحظة المراجعة")]
    [MaxLength(HR.Health.Domain.Entities.EmergencyOverride.ReasonMaxLength)]
    public string? Note { get; set; }
}
