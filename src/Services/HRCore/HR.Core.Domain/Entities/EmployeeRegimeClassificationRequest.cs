using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Core.Domain.Entities;

public enum RegimeRequestStatus
{
    [Display(Name = "بانتظار الاعتماد")]
    Pending = 0,

    [Display(Name = "معتمد")]
    Approved = 1,

    [Display(Name = "معاد")]
    Returned = 2
}

/// <summary>
/// PLAN-82 (P-10, D-82-3): one person's proposal of an employee's service regime — his first one, or a change of the one he has. Another person
/// decides it; until then his record and its open exception stay as they are. One is open for an employee at a time.
/// </summary>
public class EmployeeRegimeClassificationRequest : AuditableEntity
{
    /// <summary>What Payroll keeps as a change's reference is as long.</summary>
    public const int ReferenceMaxLength = 100;

    public const int TextMaxLength = 500;

    public Guid EmployeeId { get; set; }

    /// <summary>The open record the proposal was written against.</summary>
    public Guid EmploymentRecordId { get; set; }

    /// <summary>The regime he had when it was proposed; none for a first classification.</summary>
    [MaxLength(50)]
    public string? FromRegimeId { get; set; }

    [Required, MaxLength(50)]
    public string ToRegimeId { get; set; } = string.Empty;

    /// <summary>The condition of a change (<c>ServiceRegimeTransitionRules</c>); none for a first classification.</summary>
    [MaxLength(100)]
    public string? ConditionCode { get; set; }

    [Required, MaxLength(ReferenceMaxLength)]
    public string DecisionReference { get; set; } = string.Empty;

    /// <summary>The date the decision names. None: a first classification holds from the record's start.</summary>
    public DateOnly? EffectiveFrom { get; set; }

    [Required, MaxLength(TextMaxLength)]
    public string Reason { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTime RequestedAt { get; set; }

    public RegimeRequestStatus Status { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    /// <summary>Why it was returned.</summary>
    [MaxLength(TextMaxLength)]
    public string? DecisionNote { get; set; }

    public virtual Employee? Employee { get; set; }

    public virtual EmploymentRecord? EmploymentRecord { get; set; }
}
