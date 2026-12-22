using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>PLAN-75 (P-7): how the decision reached the employee.</summary>
public enum DisciplinaryNotificationMethod
{
    [Display(Name = "تسليم شخصي")]
    InPerson = 0,
    [Display(Name = "كتاب رسمي")]
    OfficialLetter = 1
}
