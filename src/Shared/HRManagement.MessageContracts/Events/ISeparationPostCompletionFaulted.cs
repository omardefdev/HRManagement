namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-63 (§1, G-SEP-13): HR.Core could not apply a completed separation (its status refused the transition). Published by HR.Core's
/// <c>SeparationCompletedConsumer</c> through its consumer outbox; HR.Contracts opens a person's intervention and marks the record's
/// <c>PostCompletionIssue</c>. The record stays <c>Completed</c>: no saga resumes or cancels this.
/// </summary>
public interface ISeparationPostCompletionFaulted
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}
