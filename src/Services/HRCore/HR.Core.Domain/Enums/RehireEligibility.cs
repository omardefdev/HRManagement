using System.ComponentModel.DataAnnotations;

namespace HR.Core.Domain.Enums;

/// <summary>
/// PLAN-63 (§4, D-SEP-7): whether a separated employee may be hired again, recorded by the separation's completion from
/// <c>Separation:Rehire:EligibilityByType</c>. None recorded (a separation before this release) is treated as <see cref="RequiresReview"/>.
/// </summary>
public enum RehireEligibility
{
    [Display(Name = "مؤهل لإعادة التعيين")]
    Eligible,

    [Display(Name = "يتطلب مراجعة واعتماد")]
    RequiresReview,

    [Display(Name = "غير مؤهل لإعادة التعيين")]
    Ineligible
}
