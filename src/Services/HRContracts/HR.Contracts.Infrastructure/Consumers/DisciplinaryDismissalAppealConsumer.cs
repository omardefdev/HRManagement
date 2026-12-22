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
/// PLAN-76 (P-9, P-10): an appeal that revoked an executed dismissal, or modified it to a lighter sanction. The separation the dismissal opened
/// (its source is the decision) is cancelled with that reason while it is still a draft; one that moved on is flagged for a person — an open
/// intervention on the record, as PLAN-63 flags a post-completion issue, and the record's <c>PostCompletionIssue</c> once it completed. An
/// executed separation is never reversed by the system: its reversal is a rehire (PLAN-63's path, by a person). Applies to decisions from
/// before PLAN-76 too. A typed decision whose separation is not here yet throws: the effect's message is on its way.
/// </summary>
public sealed class DisciplinaryDismissalAppealConsumer(
    ContractsDbContext db,
    IMediator mediator,
    ILogger<DisciplinaryDismissalAppealConsumer> logger) : IConsumer<IDisciplinaryAppealDecided>
{
    public const string RevokedReason = "أُلغي قرار التسريح التأديبي بالاستئناف";
    public const string ModifiedReason = "عُدّل قرار التسريح التأديبي بالاستئناف إلى عقوبة أخف";
    public const string FlagPrefix = "قرار التسريح التأديبي تغيّر بالاستئناف بعد بدء إنهاء الخدمة";

    public async Task Consume(ConsumeContext<IDisciplinaryAppealDecided> context)
    {
        var m = context.Message;
        var revoked = string.Equals(m.Outcome, "Revoked", StringComparison.Ordinal);
        var modified = string.Equals(m.Outcome, "Modified", StringComparison.Ordinal);
        if (!m.EffectPublished || !(revoked || modified)
            || !string.Equals(m.ActionType, DisciplinaryDismissalSeparationConsumer.Dismissal, StringComparison.Ordinal))
            return;

        var record = await db.SeparationRecords.FirstOrDefaultAsync(
            r => r.SourceKind == SeparationSourceKind.Compliance && r.SourceEntityId == m.ActionId, context.CancellationToken);
        if (record is null)
        {
            if (m.EffectHadSnapshot)
                throw new InvalidOperationException("The dismissal's separation is not here yet: the effect's message comes first.");
            return;
        }

        var reason = revoked ? RevokedReason : ModifiedReason;
        if (record.Status == SeparationStatus.Cancelled)
            return;

        if (record.Status == SeparationStatus.Draft)
        {
            var (ok, error) = await mediator.Send(new CancelSeparationCommand(record.Id, reason, null), context.CancellationToken);
            if (!ok)
                logger.LogWarning("Separation {RecordId} of an appealed dismissal could not be cancelled: {Error}", record.Id, error);
            return;
        }

        var flag = $"{FlagPrefix}: {reason}";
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
            Reason = flag.Length <= 200 ? flag : flag[..200],
            FailedParty = "Compliance",
            Status = ProcessInterventionStatuses.Open,
            TenantId = record.TenantId
        });
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogWarning("Separation {RecordId}: its dismissal was changed by an appeal after the separation moved on; a person decides.", record.Id);
    }
}
