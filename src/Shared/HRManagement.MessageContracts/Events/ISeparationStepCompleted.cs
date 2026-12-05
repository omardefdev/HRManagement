namespace HRManagement.MessageContracts.Events;

/// <summary>
/// Retired by PLAN-63 (§3): it was published when a manual separation item was completed and had no consumer; nothing publishes it
/// now. The contract stays for a message already in a queue.
/// </summary>
[Obsolete("PLAN-63: no longer published (it never had a consumer); the separation's checklist item is the record.")]
public interface ISeparationStepCompleted
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string StepName { get; }
    DateTime CompletedAt { get; }
    string? Notes { get; }
    string SourceSystem { get; }
    string? CorrelationId { get; }

    Guid? TenantId => null;


    int SchemaVersion => 1;
}
