namespace HRManagement.MessageContracts.Events;

public interface ITransactionArchived
{
    Guid TransactionId { get; }
    Guid EmployeeId { get; }
    DateTime ArchivedAt { get; }
    string ArchiveRef { get; }
    string SourceSystem { get; }
    string? CorrelationId { get; }

    Guid? TenantId => null;

    /// <summary>PLAN-81 (P-4): the kind of the archived record (<c>hire</c>, <c>separation</c>, <c>leave-approval</c>, <c>advance-approval</c>).</summary>
    string? SourceType => null;

    /// <summary>
    /// PLAN-81 (P-4): the archived record's id. For a separation <see cref="TransactionId"/> is empty and this is the separation record's id.
    /// </summary>
    Guid? SourceId => null;


    int SchemaVersion => 1;
}
