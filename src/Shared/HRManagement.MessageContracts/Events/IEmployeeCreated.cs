namespace HRManagement.MessageContracts.Events;

public interface IEmployeeCreated
{
    Guid EmployeeId { get; }
    string FullName { get; }

    /// <summary>
    /// SHA-256 of the national identifier, not the identifier itself.
    /// <para>
    /// The raw number used to travel on this event and was then persisted by every subscriber —
    /// copied into analytics payloads, embedded in IT ticket descriptions, and used as a directory
    /// username. That spread the most sensitive identifier the system holds across four databases
    /// that have no business holding it. Subscribers that need to correlate an employee across
    /// services can compare hashes; nothing downstream needs the number itself.
    /// </para>
    /// </summary>
    string NationalIdHash { get; }

    string EmploymentType { get; }
    Guid? TenantId { get; }
    Guid? PrimaryOrgUnitId { get; }
    string? CorrelationId { get; }

    Guid? FundedPositionId => null;

    string? PositionCode => null;

    /// <summary>SYR-003: HRCore service regime id (law50/law53/special_*).</summary>
    string? LegalRegimeId => null;

    /// <summary>SYR-007: mapped payroll regime code (LAW_50_2004/LAW_53_2021).</summary>
    string? PayrollRegimeCode => null;

    /// <summary>
    /// PLAN-71 (P-5, schema 7): the date this hire's service starts — the employee's hire date as HR.Core holds it (the Create form, the
    /// import), or the appointment's expected start (a recruitment hire, and a rehire's new appointment). HR.Contracts cuts the year's leave
    /// entitlement to it. Optional and added at the end (REL-004 §5): an older publisher sends none, and a consumer that does not read it
    /// is untouched; HR.Contracts then asks HR.Core for the hire date, and makes no balance when there is none.
    /// </summary>
    DateOnly? ServiceStartDate => null;

    /// <summary>
    /// PLAN-82 (P-6, schema 8): the import batch that brought this employee; none for a hire. An imported employee is already at work, so
    /// IT.Infra opens no ticket and IDCard makes no draft request for him; every other subscriber works as for a hire.
    /// </summary>
    Guid? ImportId => null;

    /// <summary>
    /// PLAN-82 (P-6, P-9, schema 8): whether his login is made in Keycloak at once (<c>true</c>) or later, by the directory's own tool
    /// (<c>false</c>). None means «as before»: at once.
    /// </summary>
    bool? ProvisionIdentity => null;

    int SchemaVersion => 8;
}
