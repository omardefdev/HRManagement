namespace HRManagement.MessageContracts.Events;

public interface ITransferExecuted
{
    Guid EmployeeId { get; }
    Guid FromOrgUnitId { get; }
    Guid ToOrgUnitId { get; }
    DateTime ExecutedAt { get; }

    Guid? TransferRequestId => null;

    /// <summary>Sent empty since PLAN-73 and read by nobody (Payroll's final event applies nothing).</summary>
    decimal? SalaryChange => null;

    /// <summary>Sent empty since PLAN-73 (D-73-1).</summary>
    decimal? AllowanceChange => null;
    Guid? CorrelationId => null;
    string? SourceSystem => null;

    Guid? TenantId => null;

    /// <summary>SYR-008: HRCore service regime before transfer.</summary>
    string? FromLegalRegimeId => null;

    /// <summary>SYR-008: target service regime when cross-regime transfer.</summary>
    string? ToLegalRegimeId => null;

    /// <summary>SYR-008: mapped payroll regime code after transfer.</summary>
    string? PayrollRegimeCode => null;

    string? TransitionDecisionRef => null;

    string? ConditionCode => null;

    string? ConflictNotes => null;

    /// <summary>PLAN-73: the decision's effective date (<see cref="ExecutedAt"/> is the moment of the execution, kept for the audit).</summary>
    DateOnly? EffectiveDate => null;

    /// <summary>PLAN-73: the grade the request named (empty: the same grade).</summary>
    string? TargetPayGradeCode => null;

    int SchemaVersion => 4;
}
