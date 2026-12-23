using System.ComponentModel.DataAnnotations;

namespace HR.Health.Domain.Enums;

/// <summary>PLAN-78 (P-5): the second clinician's review of an emergency override.</summary>
public enum EmergencyOverrideOutcome
{
    [Display(Name = "مؤيَّد")]
    Upheld = 0,

    [Display(Name = "معترَض عليه")]
    Objected = 1
}
