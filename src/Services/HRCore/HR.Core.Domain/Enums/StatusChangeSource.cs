namespace HR.Core.Domain.Enums;

/// <summary>
/// PLAN-61 (§2, G-SEP-10): who asks for an employee's status to change. Every call of
/// <see cref="Services.EmployeeLifecycleService.TryChangeStatus"/> names it (a required parameter), and only the separation journey's
/// completion ends a service; only the legal lifecycle anonymizes or merges.
/// </summary>
public enum StatusChangeSource
{
    /// <summary>The employee's edit page (HR.Core's own form).</summary>
    ManualEdit,

    /// <summary>An approved employee correction.</summary>
    Correction,

    /// <summary>HR.Health's medical committee decision or recommendation.</summary>
    Medical,

    /// <summary>The separation journey's completion (<c>SeparationCompletedConsumer</c>): the one source of a terminal status.</summary>
    SeparationCompleted,

    /// <summary>The legal lifecycle (anonymize, merge, unmerge): the one source of <c>Anonymized</c> and <c>Merged</c>.</summary>
    LegalLifecycle,

    /// <summary>Re-employment after a separation (PLAN-63).</summary>
    Rehire,

    /// <summary>PLAN-76 (P-8): a disciplinary sanction's suspension — its start, its return, its lift by an appeal. The one source that leaves a
    /// disciplinary suspension while it is in force.</summary>
    DisciplinarySanction
}
