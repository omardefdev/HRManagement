using System.ComponentModel.DataAnnotations;

namespace HR.Contracts.Domain.Enums;

/// <summary>
/// PLAN-61 (§3-§5): where a separation record came from. A person's form is <see cref="Manual"/>; every other source is an inbound event,
/// and opens one Draft only (the source's partial unique index).
/// </summary>
public enum SeparationSourceKind
{
    [Display(Name = "يدوي")]
    Manual,
    [Display(Name = "الخدمة الذاتية")]
    Ess,
    [Display(Name = "الامتثال — إجراء تأديبي")]
    Compliance,
    [Display(Name = "الصحة — لجنة طبية")]
    Health,
    [Display(Name = "حكم قضائي")]
    Judicial
}
