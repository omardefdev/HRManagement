using System.ComponentModel.DataAnnotations;

namespace HR.Health.Domain.Enums;

/// <summary>PLAN-78 (P-4): where a consent came from. Appended only: the stored numbers keep their meaning.</summary>
public enum MedicalConsentOrigin
{
    [Display(Name = "مسجلة من صفحة الملف")]
    Recorded = 0,

    [Display(Name = "مرحّلة من الحقول القديمة")]
    CarriedOver = 1,

    [Display(Name = "بيانات تجريبية")]
    Seed = 2
}
