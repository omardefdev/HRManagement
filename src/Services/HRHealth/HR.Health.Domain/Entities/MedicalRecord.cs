using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "الملف الطبي")]
public class MedicalRecord : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "التاريخ الطبي")]
    [AuditRedact]
    public string? MedicalHistory { get; set; }

    [Display(Name = "الحالات الحالية")]
    [AuditRedact]
    public string? CurrentConditions { get; set; }

    [Display(Name = "الحساسيات")]
    [AuditRedact]
    public string? Allergies { get; set; }

    [Display(Name = "الإعاقات")]
    [AuditRedact]
    public string? Disabilities { get; set; }

    [Display(Name = "تاريخ آخر فحص")]
    public DateOnly? LastExamDate { get; set; }

    // PLAN-78 (P-4): the four consent fields (ConsentGivenAt, ConsentPurpose, ConsentExpiresAt, ConsentWithdrawnAt) left the model for
    // MedicalConsent. Their columns stay in the database, unread and unwritten, so the previous release still reads a record after a
    // rollback; dropping them is deferred to the wave's end (reports/wave2a-deferred.md).

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public ICollection<MedicalCommitteeReport> CommitteeReports { get; set; } = new List<MedicalCommitteeReport>();

    public ICollection<MedicalConsent> Consents { get; set; } = new List<MedicalConsent>();
}
