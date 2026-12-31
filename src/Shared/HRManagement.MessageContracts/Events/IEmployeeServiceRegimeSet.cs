namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-82 (P-10): two people decided an employee's service regime — his first one, or a change. HR.Core publishes it with the decision;
/// Payroll gives his pay profile the regime's code. A transfer that changes the regime has its own way to Payroll (PLAN-73) and publishes none.
/// </summary>
public interface IEmployeeServiceRegimeSet
{
    Guid EmployeeId { get; }

    /// <summary>HR.Core's regime id (law50, law53, special_*).</summary>
    string LegalRegimeId { get; }

    /// <summary>The regime's payroll code (LAW_50_2004, LAW_53_2021); none for a regime Payroll has no rules for.</summary>
    string? PayrollRegimeCode { get; }

    DateOnly EffectiveFrom { get; }

    /// <summary>The number of the decision, as the proposal gave it.</summary>
    string DecisionReference { get; }

    Guid? TenantId => null;

    int SchemaVersion => 1;
}
