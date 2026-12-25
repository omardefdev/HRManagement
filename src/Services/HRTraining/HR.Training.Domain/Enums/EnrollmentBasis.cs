using System.ComponentModel.DataAnnotations;

namespace HR.Training.Domain.Enums;

/// <summary>PLAN-80 (P-5, D-80-1): why an employee is enrolled. Stored as a number; a new basis is appended, never renumbered.</summary>
public enum EnrollmentBasis
{
    [Display(Name = "ترشيح معتمد")]
    Nomination = 0,

    [Display(Name = "تسجيل مباشر بقرار المعتمد")]
    Direct = 1
}
