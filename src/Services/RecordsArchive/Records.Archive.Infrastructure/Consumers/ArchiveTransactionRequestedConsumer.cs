using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using MassTransit;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-81 (P-9): HR.Contracts asks again for a transaction the archive has not answered for. The same way as the event's own: the item is found,
/// an older separation's is taken, or it is made — and answered for.
/// </summary>
public class ArchiveTransactionRequestedConsumer(ArchiveIngestionService ingestion) : IConsumer<IArchiveTransactionRequested>
{
    public Task Consume(ConsumeContext<IArchiveTransactionRequested> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 1, nameof(IArchiveTransactionRequested));
        if (ArchiveSourceTypes.Find(m.SourceType) is { AnswersTransaction: false })
            throw new InvalidOperationException($"لا تنتظر أي معاملة جواب الأرشيف عن النوع «{m.SourceType}».");

        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(m.SourceType, m.SourceId, m.EmployeeId, m.CompletedAt, nameof(IArchiveTransactionRequested), m.TransactionId, m.CorrelationId),
            context, context.CancellationToken);
    }
}
