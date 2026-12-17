namespace HRManagement.MessageContracts.Events;

/// <summary>
/// A promotion was executed. PLAN-74 (version 2, REL-004 by addition): published by the promotion saga when Payroll has applied the
/// grade and the base; it informs and does not act — Payroll's consumer applies nothing, HR.Core records the grade and moves the employee
/// to the held position. A version 1 message (no grade code) is accepted, counted and writes nothing.
/// </summary>
public interface IPromotionExecuted
{
    Guid PromotionRequestId { get; }
    Guid EmployeeId { get; }
    string? SourceLegalRegimeId { get; }

    /// <summary>Version 1's typed numbers: sent 0 since PLAN-74 (never removed or re-meant).</summary>
    int FromGrade { get; }
    int ToGrade { get; }
    int FromStep { get; }
    int ToStep { get; }
    string TransitionDecisionRef { get; }
    DateTime EffectiveDate { get; }
    Guid CorrelationId { get; }
    string SourceSystem { get; }

    Guid? TenantId => null;

    /// <summary>PLAN-74: the grades by their codes in Payroll's scale. Null in version 1.</summary>
    string? FromGradeCode => null;

    string? ToGradeCode => null;

    /// <summary>PLAN-74: the step HR.Core records (no pay meaning). Null in version 1.</summary>
    int? GradeStep => null;

    /// <summary>PLAN-74: the funded position held for the promotion, which the employee now occupies. Null: the regime asks for none.</summary>
    Guid? HeldPositionId => null;

    string? HeldPositionCode => null;

    /// <summary>PLAN-74: the execution attempt the saga ran (Payroll's movement reference).</summary>
    Guid? ExecutionId => null;

    int SchemaVersion => 2;
}
