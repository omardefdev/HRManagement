using System.ComponentModel.DataAnnotations;

namespace HR.Health.Domain.Enums;

public enum MedicalCommitteeRecommendation
{
    [Display(Name = "عودة للعمل")]
    ReturnToWork,
    [Display(Name = "مهام محدودة")]
    LimitedDuties,
    [Display(Name = "تقاعد")]
    Retirement,
    [Display(Name = "أخرى")]
    Other,
    // PLAN-78 (P-7): appended, so the stored numbers keep their meaning. No «إنهاء» type: a committee's retirement opens the Medical
    // separation in HR.Contracts.
    [Display(Name = "عمل مكتبي")]
    DeskWork,
    [Display(Name = "تعويض")]
    Compensation
}
