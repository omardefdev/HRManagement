using Compliance.Domain.Entities;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;

namespace Compliance.Infrastructure.Consumers;

/// <summary>
/// PLAN-46 (section 4): HR.Core's outcome for a disciplinary action, applied by this consumer and by the sweep through the same
/// <see cref="DisciplinaryApprovalService.ApplyOutcomeAsync"/>. PLAN-75: an approval publishes nothing but an approved expedited execution;
/// <see cref="IDisciplinaryActionTaken"/> is staged when the decision becomes final (<see cref="DisciplinaryDecisionService"/>). Compliance runs the consumer outbox, so the status and the message commit
/// together, and a redelivery finds the action approved and publishes nothing.
/// </summary>
public sealed class DisciplinaryApprovalOutcomeConsumer(DisciplinaryApprovalService approvals) : IConsumer<IWorkflowOutcomeDecided>
{
    public Task Consume(ConsumeContext<IWorkflowOutcomeDecided> context) =>
        string.Equals(context.Message.EntityType, DisciplinaryApprovalService.EntityType, StringComparison.Ordinal)
            ? approvals.ApplyOutcomeAsync(context.Message, context.CancellationToken)
            : Task.CompletedTask;

    /// <summary>
    /// The payload payroll has always read (<c>PenaltyDays</c> stays 0: PLAN-76's effect travels in <c>Effect</c>). The message id comes from
    /// the action, so payroll's inbox drops any second copy whatever its path. PLAN-75: staged when the decision becomes final (by the
    /// finality job or an appeal's decision), or at the approval of an expedited execution; a decision an appeal modified carries its lighter
    /// type. PLAN-76 (P-6): a typed decision carries its frozen effect (the substitute's once an appeal modified it) and the effect's day; the
    /// decision stores that day and its erasure's day in the same save. <c>Notes</c> stays for the two consumers that read it today.
    /// </summary>
    [StagesOutboxMessages]
    public static Task StageActionTakenAsync(IPublishEndpoint publish, DisciplinaryAction action, DateOnly effectFrom, CancellationToken ct)
    {
        var effect = SanctionEffectSnapshot.FromJson(action.EffectiveSnapshotJson ?? action.EffectSnapshotJson);
        action.EffectFrom = effectFrom;
        action.ErasureDueOn = effect?.ErasureMonths is int months ? effectFrom.AddMonths(months) : null;
        return publish.Publish<IDisciplinaryActionTaken>(new
        {
            action.EmployeeId,
            ActionType = (action.EffectiveActionType ?? action.ActionType).ToString(),
            action.IssuedAt,
            action.Notes,
            action.ComplaintId,
            CorrelationId = (Guid?)action.Id,
            ActionId = action.Id,
            TenantId = (Guid?)action.TenantId,
            SourceSystem = "Compliance",
            PenaltyDays = 0,
            Effect = ToDto(effect),
            EffectFrom = effect is null ? (DateOnly?)null : effectFrom
        }, p => p.MessageId = DeterministicMessageId.For<IDisciplinaryActionTaken>(action.Id), ct);
    }

    /// <summary>PLAN-76 (P-6): the frozen effect as the messages carry it (no free text of the decision).</summary>
    public static DisciplinaryEffectDto? ToDto(SanctionEffectSnapshot? snapshot) =>
        snapshot is null
            ? null
            : new DisciplinaryEffectDto(
                snapshot.Code, snapshot.NameAr, snapshot.Rank, snapshot.Category.ToString(), snapshot.LegalSourceId, snapshot.Article,
                snapshot.IsLab, snapshot.DeductionPercent, snapshot.DeductionMonths, snapshot.SuspensionDays, snapshot.SuspensionPayPercent,
                snapshot.PromotionBlockMonths, snapshot.RaiseBlockMonths, snapshot.ErasureMonths, snapshot.MonthlyCapPercent);
}
