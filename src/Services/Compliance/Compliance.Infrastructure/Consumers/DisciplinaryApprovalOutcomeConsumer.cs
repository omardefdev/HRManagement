using Compliance.Domain.Entities;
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
    /// The payload payroll has always read (<c>PenaltyDays</c> stays 0 until wave 2). The message id comes from the action, so payroll's
    /// inbox drops any second copy whatever its path. PLAN-75: staged when the decision becomes final (by the finality job or an appeal's
    /// decision), or at the approval of an expedited execution; a decision an appeal modified carries its lighter type.
    /// </summary>
    [StagesOutboxMessages]
    public static Task StageActionTakenAsync(IPublishEndpoint publish, DisciplinaryAction action, CancellationToken ct) =>
        publish.Publish<IDisciplinaryActionTaken>(new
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
            PenaltyDays = 0
        }, p => p.MessageId = DeterministicMessageId.For<IDisciplinaryActionTaken>(action.Id), ct);
}
