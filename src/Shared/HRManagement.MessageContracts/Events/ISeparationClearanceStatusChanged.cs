namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-62 (§3): a separation record's clearance moved — <c>NotStarted</c>, <c>Open</c> or <c>Closed</c> — with the number of its
/// items still open. Published by HR.Contracts through its outbox; PLAN-64 holds the settlement's payment on it.
/// </summary>
public interface ISeparationClearanceStatusChanged
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Status { get; }
    int OpenItems { get; }
    DateTime ChangedAt { get; }
    Guid? TenantId { get; }

    int SchemaVersion => 1;
}
