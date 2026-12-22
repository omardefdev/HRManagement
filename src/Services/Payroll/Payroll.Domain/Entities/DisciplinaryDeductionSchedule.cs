using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace Payroll.Domain.Entities;

/// <summary>PLAN-76 (P-7): what a typed disciplinary message did in Payroll.</summary>
public enum DisciplinaryScheduleState
{
    /// <summary>Its rows are written.</summary>
    Scheduled = 0,

    /// <summary>The sanction has no deduction and no unpaid day (a warning, a block, a dismissal, pay kept in full).</summary>
    NothingToDeduct = 1,

    /// <summary>The employee had no active pay profile on the effect's day: nothing was scheduled (an outcome, not a fault).</summary>
    NoActiveProfile = 2,

    /// <summary>An appeal modified it: its rows were brought to the standing effect.</summary>
    Revised = 3,

    /// <summary>An appeal revoked it: what no run applied was removed, what a run applied was returned.</summary>
    Revoked = 4
}

/// <summary>
/// PLAN-76 (P-7, P-10, D-76-2, D-76-3): one row for every typed <c>IDisciplinaryActionTaken</c> — the claim, unique on the decision, written in
/// the transaction of the deduction rows it schedules — also when there is nothing to deduct, so a later appeal can tell «arrived» from «not
/// yet». It keeps the effect's day, the frozen effect, the base it priced from (priced once), what it scheduled, and the appeal that revised
/// it with its refund. A posted run, a payslip and an applied row are never changed: a return is a new positive adjustment.
/// </summary>
[Display(Name = "جدول الحسم التأديبي")]
public class DisciplinaryDeductionSchedule : AuditableEntity
{
    public Guid ActionId { get; set; }

    public Guid EmployeeId { get; set; }

    public DateOnly EffectFrom { get; set; }

    /// <summary>The message's effect as it arrived (no free text of the decision).</summary>
    [MaxLength(4000)]
    public string EffectJson { get; set; } = string.Empty;

    [MaxLength(200)]
    public string SanctionName { get; set; } = string.Empty;

    public decimal BaseSalary { get; set; }

    public decimal ScheduledTotal { get; set; }

    public DisciplinaryScheduleState State { get; set; }

    /// <summary>The system's notes: a month with no room under the cap, an employee with no active profile.</summary>
    [MaxLength(1000)]
    public string? Notes { get; set; }

    public Guid? RevisedByAppealId { get; set; }

    public DateTime? RevisedAt { get; set; }

    /// <summary>The standing effect after a «modified» appeal.</summary>
    [MaxLength(4000)]
    public string? StandingEffectJson { get; set; }

    public Guid? RefundAdjustmentId { get; set; }

    public decimal? RefundAmount { get; set; }
}
