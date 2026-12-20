using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>PLAN-75 (P-8): the appeal's structured outcome. «Modified» takes a lighter type only.</summary>
public enum AppealOutcome
{
    [Display(Name = "تأييد القرار")]
    Upheld = 0,
    [Display(Name = "تعديل إلى جزاء أخف")]
    Modified = 1,
    [Display(Name = "إلغاء القرار")]
    Revoked = 2
}

/// <summary>PLAN-75 (P-8): who appeals — the employee, or his representative with the proof of his mandate.</summary>
public enum AppealAppellant
{
    [Display(Name = "الموظف نفسه")]
    Employee = 0,
    [Display(Name = "وكيل عن الموظف")]
    Representative = 1
}
