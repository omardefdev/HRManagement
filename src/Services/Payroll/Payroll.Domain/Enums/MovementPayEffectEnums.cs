using System.ComponentModel.DataAnnotations;

namespace Payroll.Domain.Enums;

/// <summary>PLAN-73: the movement whose pay effect a <c>MovementPayEffect</c> row records (one row per request).</summary>
public enum MovementPayEffectKind
{
    [Display(Name = "نقل")]
    Transfer = 0,

    [Display(Name = "انتداب")]
    Secondment = 1,

    /// <summary>PLAN-74 (P-8): a promotion; the row's movement reference is the execution attempt (the first is the request's id).</summary>
    [Display(Name = "ترفيع")]
    Promotion = 2,
}

/// <summary>PLAN-73: what the party step did with the movement's pay.</summary>
public enum MovementPayEffectOutcome
{
    /// <summary>The row is claimed and its work is in the same transaction; a committed row never keeps this state.</summary>
    [Display(Name = "قيد التطبيق")]
    Pending = 0,

    /// <summary>One system change through the applier: a dated version of the pay profile with its change request.</summary>
    [Display(Name = "طُبّق")]
    Applied = 1,

    /// <summary>Nothing of pay changes (a secondment, or a transfer that moves nothing Payroll holds); the reason says why.</summary>
    [Display(Name = "لا أثر مالي")]
    NoChange = 2,
}

/// <summary>PLAN-73 (P-7): the compensation of the movement's pay effect.</summary>
public enum MovementPayCompensation
{
    [Display(Name = "لا تعويض")]
    None = 0,

    /// <summary>Claimed by row count; its reverse change is in the same transaction. A committed row never keeps this state.</summary>
    [Display(Name = "قيد التعويض")]
    Claimed = 1,

    /// <summary>One reverse change restored the values before.</summary>
    [Display(Name = "عُوّض")]
    Compensated = 2,

    /// <summary>The movement changed no pay: nothing to undo.</summary>
    [Display(Name = "لا شيء للتعويض")]
    NothingToUndo = 3,
}
