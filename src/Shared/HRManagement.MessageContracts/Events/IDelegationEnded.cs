namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-74 (P-9): an active delegation («ندب») ended — closed, or cancelled while active — published by HR.Movements through the outbox and
/// the guard, with a deterministic message id and a ledger entry. HR.Core closes its delegation record. No pay effect (D-MOV-6).
/// </summary>
public interface IDelegationEnded
{
    Guid DelegationRequestId { get; }
    Guid EmployeeId { get; }
    DateTime EndedAt { get; }

    /// <summary><c>Closed</c> or <c>Cancelled</c>.</summary>
    string Outcome { get; }
    Guid CorrelationId { get; }
    string SourceSystem { get; }
    Guid? TenantId => null;
    int SchemaVersion => 1;
}
