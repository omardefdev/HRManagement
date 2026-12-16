namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-73 (P-4, P-5): what Payroll did with a movement's pay, published by the saga's party step in the save that did it. HR.Movements
/// keeps it as the read model of the transfer's financial impact. <see cref="Outcome"/> is <c>Applied</c> (one dated version of the pay
/// profile through the salary-change applier, <see cref="ChangeRequestId"/>), <c>NoChange</c> (with its reason) or <c>Compensated</c> (the
/// reverse change). A pending retroactive difference is recorded here and not paid (D-MOV-8, PAY-H).
/// </summary>
public interface IMovementPayEffectApplied
{
    /// <summary><c>Transfer</c> or <c>Secondment</c>.</summary>
    string MovementType { get; }
    Guid MovementRequestId { get; }
    Guid EmployeeId { get; }
    string Outcome { get; }
    string? NoChangeReason => null;
    Guid? ChangeRequestId => null;
    DateOnly EffectiveDate { get; }
    DateOnly? AppliedFrom => null;
    string? PayGradeCodeBefore => null;
    string? PayGradeCodeAfter => null;
    decimal? BaseSalaryBefore => null;
    decimal? BaseSalaryAfter => null;
    Guid? OrgUnitBeforeId => null;
    Guid? OrgUnitAfterId => null;
    string? RegimeCodeBefore => null;
    string? RegimeCodeAfter => null;
    decimal? PendingRetroAmount => null;
    DateOnly? PendingFrom => null;
    DateOnly? PendingTo => null;
    DateTime OccurredAt { get; }
    Guid? TenantId => null;
    int SchemaVersion => 1;
}
