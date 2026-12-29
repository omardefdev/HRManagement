using HRManagement.MessageContracts.Events;
using MassTransit;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>PLAN-81 (P-4): a finished hire's archive item, under its transaction's id, answered for to HR.Contracts.</summary>
public class HireCaseCompletedConsumer(ArchiveIngestionService ingestion) : IConsumer<IHireCaseCompleted>
{
    public Task Consume(ConsumeContext<IHireCaseCompleted> context)
    {
        var m = context.Message;
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.Hire.Code, m.ServiceTransactionId, m.EmployeeId, m.CompletedAt, nameof(IHireCaseCompleted),
                m.ServiceTransactionId, m.CorrelationId),
            context, context.CancellationToken);
    }
}
