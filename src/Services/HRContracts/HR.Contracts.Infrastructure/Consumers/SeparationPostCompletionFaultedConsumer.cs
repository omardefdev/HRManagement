using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Contracts.Infrastructure.Consumers;

/// <summary>
/// PLAN-63 (§1, P-4, G-SEP-13): HR.Core refused to apply a completed separation (the status could not change). It is never only a warning:
/// a person's intervention opens on the record (type Separation, «تعذر تطبيق الحالة في HR.Core: …», the party HR.Core) and the record's
/// <c>PostCompletionIssue</c> is set. The record stays Completed; the intervention is neither resumed nor cancelled — a person fixes HR.Core
/// and resolves it.
/// </summary>
public class SeparationPostCompletionFaultedConsumer(
    ContractsDbContext db,
    ILogger<SeparationPostCompletionFaultedConsumer> logger) : IConsumer<ISeparationPostCompletionFaulted>
{
    public async Task Consume(ConsumeContext<ISeparationPostCompletionFaulted> context)
    {
        var m = context.Message;
        var record = await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == m.SeparationRecordId, context.CancellationToken);
        if (record is null)
        {
            logger.LogWarning("HR.Core refused a completed separation of employee {EmployeeId} with no separation record here.", m.EmployeeId);
            return;
        }

        record.PostCompletionIssue = true;
        // PLAN-63 (review): its own intervention, whatever else is open (the saga's end closes the others, never this one).
        var open = (await db.ProcessInterventions
                .Where(i => i.SagaType == SagaTypeNames.Separation && i.CorrelationId == record.Id && i.Status == ProcessInterventionStatuses.Open)
                .Select(i => i.Reason)
                .ToListAsync(context.CancellationToken))
            .Any(r => r.StartsWith("تعذر تطبيق الحالة في HR.Core", StringComparison.Ordinal));
        if (!open)
        {
            var reason = string.IsNullOrWhiteSpace(m.Reason) ? "تعذر تطبيق الحالة في HR.Core" : m.Reason.Trim();
            db.ProcessInterventions.Add(new ProcessIntervention
            {
                SagaType = SagaTypeNames.Separation,
                CorrelationId = record.Id,
                Reason = reason.Length <= 200 ? reason : reason[..200],
                FailedParty = "HR.Core",
                Status = ProcessInterventionStatuses.Open,
                TenantId = record.TenantId
            });
        }

        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogWarning("Separation {RecordId}: completed, but HR.Core refused its status; an intervention is open.", record.Id);
    }
}
