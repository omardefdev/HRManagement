using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Contracts.Infrastructure.Consumers;

/// <summary>
/// PLAN-78 (P-10): a medical committee revised a retirement decision (its model is <see cref="DisciplinaryDismissalAppealConsumer"/>). The
/// separation whose source is the original report — a Draft with no later source — is cancelled with the revision's reason
/// (<see cref="CancelSeparationCommand"/>); one that moved on, that carries later sources, or that only cites the report among its later
/// sources gets an open intervention for a person, and <c>PostCompletionIssue</c> once it completed. Nothing executed is reversed. No
/// separation at all → logged. Bound to the message's agency.
/// </summary>
public sealed class MedicalDecisionRevisedConsumer(
    ContractsDbContext db,
    IMediator mediator,
    ILogger<MedicalDecisionRevisedConsumer> logger) : IConsumer<IMedicalDecisionRevised>
{
    public const string RevisedReason = "عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية";
    public const string FlagPrefix = "القرار الطبي تغيّر بقرار مراجعة بعد بدء إنهاء الخدمة";

    public async Task Consume(ConsumeContext<IMedicalDecisionRevised> context)
    {
        var m = context.Message;
        if (!string.Equals(m.OriginalMedicalRef, MedicalDecisionIssuedConsumer.MedicalRetirement, StringComparison.Ordinal))
            return;

        var record = await db.SeparationRecords.FirstOrDefaultAsync(
            r => r.SourceKind == SeparationSourceKind.Health && r.SourceEntityId == m.OriginalDecisionId, context.CancellationToken);
        var joined = false;
        if (record is null)
        {
            var reference = $"MedicalCommitteeReport:{m.OriginalDecisionId:D}";
            record = await db.SeparationRecords
                .Where(r => r.LaterSourceReferences != null && r.LaterSourceReferences.Contains(reference))
                .OrderByDescending(r => r.CreatedAt)
                .FirstOrDefaultAsync(context.CancellationToken);
            joined = record is not null;
        }

        if (record is null)
        {
            logger.LogWarning("Medical decision {DecisionId} was revised and opened no separation record: nothing to cancel.", m.OriginalDecisionId);
            return;
        }

        if (record.Status == SeparationStatus.Cancelled)
            return;

        if (record.Status == SeparationStatus.Draft && !joined && string.IsNullOrWhiteSpace(record.LaterSourceReferences))
        {
            var (ok, error) = await mediator.Send(new CancelSeparationCommand(record.Id, RevisedReason, null), context.CancellationToken);
            if (!ok)
                logger.LogWarning("Separation {RecordId} of a revised medical decision could not be cancelled: {Error}", record.Id, error);
            return;
        }

        var flag = $"{FlagPrefix}: {RevisedReason}";
        if (flag.Length > 200)
            flag = flag[..200];
        var flagged = await db.ProcessInterventions.AnyAsync(
            i => i.SagaType == SagaTypeNames.Separation && i.CorrelationId == record.Id && i.Reason == flag, context.CancellationToken);
        if (flagged)
            return;

        if (record.Status == SeparationStatus.Completed)
            record.PostCompletionIssue = true;
        db.ProcessInterventions.Add(new ProcessIntervention
        {
            SagaType = SagaTypeNames.Separation,
            CorrelationId = record.Id,
            Reason = flag,
            FailedParty = "HR.Health",
            Status = ProcessInterventionStatuses.Open,
            TenantId = record.TenantId
        });
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogWarning("Separation {RecordId}: its medical decision was revised after the separation moved on; a person decides.", record.Id);
    }
}
