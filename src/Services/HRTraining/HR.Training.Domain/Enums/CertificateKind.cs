using System.ComponentModel.DataAnnotations;

namespace HR.Training.Domain.Enums;

/// <summary>PLAN-80 (P-8): the path a certificate of the register was issued on. Stored as a number; a new kind is appended.</summary>
public enum CertificateKind
{
    [Display(Name = "دورة حضورية")]
    Classroom = 0,

    [Display(Name = "تعلّم إلكتروني")]
    ELearning = 1
}
