using HRManagement.MessageContracts.Events;
using MassTransit;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-81 (P-4): a resolved complaint's archive item, under the complaint's id. Its event names no employee, so the item is central; the
/// complaint's subject and its resolution are free text, and neither reaches the title or a log line.
/// </summary>
public class ComplaintResolvedArchiveConsumer(ArchiveIngestionService ingestion) : IConsumer<IComplaintResolved>
{
    public Task Consume(ConsumeContext<IComplaintResolved> context)
    {
        var m = context.Message;
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.Complaint.Code, m.ComplaintId, null, m.ResolvedAt, nameof(IComplaintResolved)),
            context, context.CancellationToken);
    }
}
