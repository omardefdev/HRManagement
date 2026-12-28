using HRManagement.MessageContracts.Events;
using MassTransit;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-81 (P-4): a completed separation's archive item, under its record's id, answered for to HR.Contracts, which finds its transaction by
/// the record (the event carries no transaction). A message with no record id has no key: it goes to <c>_error</c> with that reason.
/// </summary>
public class SeparationCompletedConsumer(ArchiveIngestionService ingestion) : IConsumer<ISeparationCompleted>
{
    public Task Consume(ConsumeContext<ISeparationCompleted> context)
    {
        var m = context.Message;
        if (m.SeparationRecordId is not { } recordId || recordId == Guid.Empty)
            throw new InvalidOperationException("رسالة إنهاء خدمة بلا معرّف سجلها: لا مفتاح لعنصر الأرشيف.");
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.Separation.Code, recordId, m.EmployeeId, m.OccurredAt, nameof(ISeparationCompleted),
                CorrelationId: m.CorrelationId),
            context, context.CancellationToken);
    }
}
