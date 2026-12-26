using System.ComponentModel.DataAnnotations;
using HR.Training.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Training.Domain.Entities;

/// <summary>
/// PLAN-80 (P-8, G-TBH-07, D-TBH-10): the one register of certificates, for the classroom and the e-learning path. A certificate is issued
/// only for a pass, under a random code (<see cref="Services.CertificateCode"/>) that a global index (<see cref="TrainingCertificateCode"/>)
/// points to; it keeps the course's title and code as they were at the issue and the holder's masked name (read once from HR.Core). It is
/// never deleted; a revocation keeps who revoked it, when and why. The enrollment's old <c>CertificateNo</c> and the old
/// <c>LearningCertificates</c> table stay in the database, written and read by nobody.
/// </summary>
[Display(Name = "شهادة تدريب")]
public class TrainingCertificate : BaseEntity
{
    /// <summary>The sixteen symbols, upper case, without separators.</summary>
    [Required]
    [MaxLength(Services.CertificateCode.Length)]
    [Display(Name = "رمز الشهادة")]
    public string Code { get; set; } = string.Empty;

    [Display(Name = "المسار")]
    public CertificateKind Kind { get; set; }

    /// <summary>The enrollment it belongs to: a classroom enrollment or a learning enrollment, by <see cref="Kind"/>.</summary>
    [Display(Name = "التسجيل")]
    public Guid EnrollmentId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "الدورة")]
    public Guid CourseId { get; set; }

    [Required]
    [MaxLength(200)]
    [Display(Name = "عنوان الدورة عند الإصدار")]
    public string CourseTitleAr { get; set; } = string.Empty;

    [MaxLength(100)]
    [Display(Name = "رمز الدورة عند الإصدار")]
    public string? CourseCode { get; set; }

    [Display(Name = "الدرجة")]
    public decimal? Score { get; set; }

    /// <summary>Each word's first letter followed by «***»; null for a certificate from before PLAN-80.</summary>
    [MaxLength(200)]
    [Display(Name = "اسم الحامل المقنّع")]
    public string? HolderMaskedName { get; set; }

    [Display(Name = "تاريخ الإصدار")]
    public DateTime IssuedAt { get; set; }

    /// <summary>The number of before PLAN-80 (<c>CERT-…</c> or a seeded one); verified by the staff's API only, never on the public page.</summary>
    [MaxLength(100)]
    [Display(Name = "الرقم السابق")]
    public string? LegacyNumber { get; set; }

    [Display(Name = "الحالة")]
    public CertificateStatus Status { get; set; } = CertificateStatus.Valid;

    [Display(Name = "ألغاها")]
    public Guid? RevokedBy { get; set; }

    [Display(Name = "تاريخ الإلغاء")]
    public DateTime? RevokedAt { get; set; }

    [MaxLength(1000)]
    [Display(Name = "سبب الإلغاء")]
    public string? RevocationReason { get; set; }
}
