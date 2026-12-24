namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-78 (P-10, G-TBH-02): a medical committee revised one of its approved decisions — published once, in the save of the director's
/// approval of the revision. It names the revision, the original decision and its code, and the employee; it carries no free text. Its
/// consumers cancel what is still open on the original (a separation's Draft in HR.Contracts, a pending request in HR.Movements or
/// Payroll) and mark for a person what was already carried out; nothing executed is reversed. HR.Core writes one history row.
/// </summary>
public interface IMedicalDecisionRevised
{
    /// <summary>The approved revision's id (its committee report).</summary>
    Guid RevisionId { get; }

    /// <summary>The original decision's id (the approved report the revision names).</summary>
    Guid OriginalDecisionId { get; }

    /// <summary>The original decision's code: MEDICAL_RETIREMENT, LIMITED_DUTIES, DESK_WORK, COMPENSATION, RETURN_TO_WORK or OTHER.</summary>
    string OriginalMedicalRef { get; }

    Guid EmployeeId { get; }

    DateTime RevisedAt { get; }

    string SourceSystem { get; }

    Guid? TenantId => null;

    int SchemaVersion => 1;
}
