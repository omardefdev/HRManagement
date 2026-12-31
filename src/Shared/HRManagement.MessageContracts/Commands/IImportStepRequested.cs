namespace HRManagement.MessageContracts.Commands;

/// <summary>
/// PLAN-82 (P-5): do the next step of an import batch — its check, its units, or one part of its rows. The service that owns the batch is
/// named by <see cref="ServiceKey"/>, as <see cref="IExportJobRequested"/> names its own; the others pass the message over. The step reads
/// from the batch what is due, so a message that comes twice, late or for an ended batch does nothing twice.
/// </summary>
public interface IImportStepRequested
{
    string ServiceKey { get; }

    Guid BatchId { get; }

    int SchemaVersion => 1;
}
