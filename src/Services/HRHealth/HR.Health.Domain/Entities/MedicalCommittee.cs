using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

/// <summary>
/// PLAN-78 (P-6, D-TBH-2): a medical committee the occupational-health director formed. Its members are clinicians who asked to join it
/// and whom the director confirmed, with their days; one of them chairs. It can sit when at least three confirmed members are within their
/// days, one of them the chair.
/// </summary>
[Display(Name = "اللجنة الطبية")]
public class MedicalCommittee : BaseEntity
{
    public const int NameMaxLength = 200;

    [Display(Name = "اسم اللجنة")]
    [MaxLength(NameMaxLength)]
    public string Name { get; set; } = string.Empty;

    public Guid? FormedBy { get; set; }

    [MaxLength(MedicalCommitteeMember.NameMaxLength)]
    public string? FormedByName { get; set; }

    public DateTime FormedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    public ICollection<MedicalCommitteeMember> Members { get; set; } = new List<MedicalCommitteeMember>();
}

/// <summary>
/// PLAN-78 (P-6): a clinician's membership of a committee — asked for by the clinician himself (the request proves the role: the action
/// checks it), confirmed by the director with its first day and, if it has one, its last. A removed member's row stays, with its end.
/// One open membership per user in a committee.
/// </summary>
[Display(Name = "عضو اللجنة الطبية")]
public class MedicalCommitteeMember : BaseEntity
{
    public const int NameMaxLength = 200;

    public Guid CommitteeId { get; set; }

    /// <summary>The member's user: the token's subject.</summary>
    public Guid UserId { get; set; }

    [MaxLength(NameMaxLength)]
    public string? UserName { get; set; }

    [Display(Name = "رئيس اللجنة")]
    public bool IsChair { get; set; }

    [Display(Name = "أول يوم في العضوية")]
    public DateOnly? FirstDay { get; set; }

    [Display(Name = "آخر يوم في العضوية")]
    public DateOnly? LastDay { get; set; }

    public DateTime RequestedAt { get; set; }

    public Guid? ConfirmedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? ConfirmedByName { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public Guid? RemovedBy { get; set; }

    [MaxLength(NameMaxLength)]
    public string? RemovedByName { get; set; }

    public DateTime? RemovedAt { get; set; }

    public MedicalCommittee? Committee { get; set; }
}
