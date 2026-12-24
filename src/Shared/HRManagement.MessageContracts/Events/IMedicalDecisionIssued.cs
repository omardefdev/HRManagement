namespace HRManagement.MessageContracts.Events;

/// <summary>
/// A medical committee's decision. PLAN-78 (P-7): published once, in the save of the director's approval, for a retirement
/// (<c>MEDICAL_RETIREMENT</c>), limited duties (<c>LIMITED_DUTIES</c>), desk work (<c>DESK_WORK</c>) and a compensation
/// (<c>COMPENSATION</c>). It grows by addition (its version stays 1): <see cref="CorrelationId"/> stays the report's id;
/// <see cref="Notes"/> is sent empty, and no member carries findings, a diagnosis or any free text.
/// </summary>
public interface IMedicalDecisionIssued
{
    Guid EmployeeId { get; }
    DateTime EffectiveDate { get; }
    string MedicalRef { get; }

    /// <summary>
    /// Deprecated (DEP-2026-004, PLAN-79 P-7): sent empty since PLAN-78 and read by no consumer — no clinical text leaves HR.Health. It
    /// stays in the contract until its window ends (REL-004); Tbh079ContractTextGuardTests keeps both true.
    /// </summary>
    string? Notes { get; }

    string SourceSystem { get; }
    string? CorrelationId { get; }

    Guid? TenantId => null;

    /// <summary>PLAN-78 (P-7): the decision's id (the approved report's); a consumer that opens a request is unique on it.</summary>
    Guid? DecisionId => null;

    /// <summary>PLAN-78 (P-7): limited duties and desk work — the optional review day after the first day.</summary>
    DateTime? ReviewDate => null;

    /// <summary>PLAN-78 (P-7, D-78-2): a compensation's explicit amount, decided by the committee and approved by the director.</summary>
    decimal? CompensationAmount => null;

    /// <summary>PLAN-78 (P-7, D-78-2): a compensation's legal reference.</summary>
    string? LegalReference => null;

    int SchemaVersion => 1;
}
