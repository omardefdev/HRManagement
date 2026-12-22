using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Core.Domain.Entities;

/// <summary>
/// PLAN-76 (P-8, D-76-3): a typed disciplinary sanction as HR.Core holds it — one row per decision (unique on it), written from the effect's
/// message: the sanction's code, name and category, its legal reference and lab mark, the effect's day, the suspension's last day (calendar
/// days, the effect's day the first) and when it ended, the last days of the promotion's and the raise's blocks, the erasure's day, and the
/// appeal that revised or ended it. No free text of the decision. Nothing is deleted: a sanction no longer counts after its erasure's day.
/// </summary>
[Display(Name = "عقوبة نافذة")]
public class ActiveSanction : AuditableEntity
{
    public Guid ActionId { get; set; }

    public Guid EmployeeId { get; set; }

    [MaxLength(32)]
    public string SanctionCode { get; set; } = string.Empty;

    [MaxLength(200)]
    public string SanctionName { get; set; } = string.Empty;

    /// <summary>Minor, Major or Dismissal.</summary>
    [MaxLength(16)]
    public string Category { get; set; } = string.Empty;

    [MaxLength(140)]
    public string LegalReference { get; set; } = string.Empty;

    public bool IsLab { get; set; }

    public DateOnly EffectFrom { get; set; }

    /// <summary>The suspension's last day; null when the sanction suspends nobody.</summary>
    public DateOnly? SuspensionLastDay { get; set; }

    /// <summary>Whether the sanction set <c>Suspended</c> (an employee who was not in service keeps his status; <see cref="Note"/> says why).</summary>
    public bool SuspensionApplied { get; set; }

    /// <summary>The first day the employee is no longer suspended by it — the day after its last day, or the day an appeal lifted it. The mark
    /// of the return, once.</summary>
    public DateOnly? SuspensionEndedOn { get; set; }

    /// <summary>The last day a promotion is refused by this sanction.</summary>
    public DateOnly? PromotionBlockedUntil { get; set; }

    /// <summary>The last day a raise is blocked: stored for PAY-E, applied nowhere yet.</summary>
    public DateOnly? RaiseBlockedUntil { get; set; }

    public DateOnly? ErasureDueOn { get; set; }

    /// <summary>The appeal that revised it (modified) or ended it (revoked): applied once.</summary>
    public Guid? RevisedByAppealId { get; set; }

    [MaxLength(16)]
    public string? RevisionOutcome { get; set; }

    /// <summary>The day an appeal revoked it: from then it is not in force.</summary>
    public DateOnly? EndedOn { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    /// <summary>
    /// The days the suspension took from the employee's working days: from the effect's day to the day before it ended — by its return, or by
    /// an appeal that lifted it (a suspension an appeal shortened after its new last day counts the days he was in fact away) — and to its last
    /// day while it lasts. None when it suspended nobody (<see cref="SuspensionApplied"/>).
    /// </summary>
    public (DateOnly From, DateOnly To)? SuspendedDays()
    {
        if (!SuspensionApplied || SuspensionLastDay is not DateOnly last)
            return null;
        var to = SuspensionEndedOn is DateOnly ended ? ended.AddDays(-1) : last;
        return to < EffectFrom ? null : (EffectFrom, to);
    }

    /// <summary>In force on <paramref name="day"/>: from its effect's day, not ended by an appeal, not erased.</summary>
    public bool InForceOn(DateOnly day) =>
        EffectFrom <= day && (EndedOn is null || EndedOn > day) && (ErasureDueOn is null || ErasureDueOn > day);
}
