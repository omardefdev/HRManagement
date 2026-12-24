using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "بطاقة التأمين الصحي")]
public class InsuranceCard : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "رقم العضوية")]
    public string MemberNumber { get; set; } = null!;

    [Display(Name = "شركة التأمين")]
    public string? Provider { get; set; }

    [Display(Name = "تاريخ الإصدار")]
    public DateOnly IssueDate { get; set; }

    [Display(Name = "تاريخ الانتهاء")]
    public DateOnly ExpiryDate { get; set; }

    [Display(Name = "أفراد الأسرة")]
    public string? FamilyMembers { get; set; }

    [Display(Name = "عقد التأمين")]
    public Guid? InsuranceContractId { get; set; }

    public InsuranceContract? InsuranceContract { get; set; }

    [Display(Name = "الحالة")]
    public InsuranceCardStatus Status { get; set; } = InsuranceCardStatus.Draft;

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    /// <summary>
    /// PLAN-79 (P-6): why the card was suspended — required by the suspension, and the duplicate's mark when one active card per
    /// provider was enforced (TBH079_InsuranceCardUniqueness). Cleared when the card is activated again.
    /// </summary>
    [MaxLength(500)]
    public string? SuspensionReason { get; set; }
}
