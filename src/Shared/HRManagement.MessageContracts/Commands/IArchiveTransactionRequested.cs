namespace HRManagement.MessageContracts.Commands;

/// <summary>
/// PLAN-81 (P-9): HR.Contracts asks the archive again to keep the record of a completed hire, separation, leave or advance it has had no answer
/// for. Records.Archive makes the item, takes the older one, or finds it, and answers with <c>ITransactionArchived</c>: asking twice changes
/// nothing.
/// </summary>
public interface IArchiveTransactionRequested
{
    /// <summary>HR.Contracts' transaction.</summary>
    Guid TransactionId { get; }

    Guid EmployeeId { get; }

    /// <summary>The kind, as the archive names it (<c>ArchiveSourceCodes</c>).</summary>
    string SourceType { get; }

    /// <summary>The kind's record: the hire's transaction, the separation's record, the leave's or the advance's request.</summary>
    Guid SourceId { get; }

    /// <summary>When the work ended.</summary>
    DateTime CompletedAt { get; }

    string? CorrelationId { get; }
    string? SourceSystem { get; }
    int SchemaVersion => 1;
}
