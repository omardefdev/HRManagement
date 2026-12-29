using HRManagement.MessageContracts.Events;
using MassTransit;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>PLAN-81 (P-4): an approved leave's archive item, under its request's id, answered for to HR.Contracts.</summary>
public class LeaveApprovedConsumer(ArchiveIngestionService ingestion) : IConsumer<ILeaveApproved>
{
    public Task Consume(ConsumeContext<ILeaveApproved> context)
    {
        var m = context.Message;
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.LeaveApproval.Code, m.LeaveRequestId, m.EmployeeId, m.OccurredAt, nameof(ILeaveApproved),
                m.TransactionId, m.CorrelationId),
            context, context.CancellationToken);
    }
}

/// <summary>PLAN-81 (P-4): an approved advance's archive item, under its request's id, answered for to HR.Contracts.</summary>
public class AdvanceApprovedConsumer(ArchiveIngestionService ingestion) : IConsumer<IAdvanceApproved>
{
    public Task Consume(ConsumeContext<IAdvanceApproved> context)
    {
        var m = context.Message;
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.AdvanceApproval.Code, m.AdvanceRequestId, m.EmployeeId, m.OccurredAt, nameof(IAdvanceApproved),
                m.TransactionId, m.CorrelationId),
            context, context.CancellationToken);
    }
}
