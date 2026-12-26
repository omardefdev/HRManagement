using System.ComponentModel.DataAnnotations;

namespace HR.Training.Domain.Enums;

/// <summary>PLAN-80 (P-8): a certificate is valid until revoked with its reason; a revoked one stays revoked. Stored as a number.</summary>
public enum CertificateStatus
{
    [Display(Name = "صحيحة")]
    Valid = 0,

    [Display(Name = "ملغاة")]
    Revoked = 1
}
