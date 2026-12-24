using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

/// <summary>
/// PLAN-78 (P-7): one row per report and member — his presence and his vote (for or against the recommendation), and when. Each member
/// records his own, once, while the report is a draft; nobody records for another. Written once and frozen when the session closes.
/// </summary>
[Display(Name = "حضور جلسة اللجنة")]
public class MedicalCommitteeAttendance : BaseEntity
{
    public Guid ReportId { get; set; }

    public Guid MemberId { get; set; }

    /// <summary>The member's user (the token's subject).</summary>
    public Guid UserId { get; set; }

    [MaxLength(MedicalCommitteeMember.NameMaxLength)]
    public string? UserName { get; set; }

    public bool Present { get; set; } = true;

    /// <summary>For the recommendation (true) or against it (false).</summary>
    public bool VotesFor { get; set; }

    public DateTime RecordedAt { get; set; }

    public MedicalCommitteeReport? Report { get; set; }
}
