using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;

namespace HR.Movements.Infrastructure.Messaging;

/// <summary>
/// PLAN-40 (class A, D-40-3): the executed-promotion and executed-delegation events. Both stage the message in the bus
/// outbox and its ledger row (the caller's single save writes them with the request's state), with a message id derived
/// from the request, so the execution and a later replay (<c>MessagingRepairController</c>) are one message for the
/// consumers' inboxes.
/// </summary>
public static class MovementExecutedEvents
{
    /// <summary>
    /// PLAN-74 (P-7): the replay of an executed promotion, from the request's row — version 2 for a request that carries its grade codes
    /// (the saga's shape), the request's own version 1 for a row recorded before this plan. A replay never changes pay: Payroll's consumer
    /// of the final event applies nothing, and HR.Core's inbox takes the deterministic id once.
    /// </summary>
    [StagesOutboxMessages]
    public static async Task PublishPromotionExecutedAsync(
        MovementsDbContext db, IPublishEndpoint publish, PromotionRequest item, Guid? actor,
        string ledgerAction = PublishedEventLedger.Published, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        object message = item.CarriesGrades
            ? PromotionExecutedV2(item.Id, item.ExecutionId ?? item.Id, item.EmployeeId, item.SourceLegalRegimeId, item.TransitionDecisionRef,
                item.EffectiveDate, item.FromGradeCode!, item.ToGradeCode!, item.ToStep > 0 ? item.ToStep : null, item.HeldPositionId,
                item.HeldPositionCode, item.TenantId == Guid.Empty ? null : item.TenantId, "HR.Movements")
            : new
            {
                PromotionRequestId = item.Id,
                item.EmployeeId,
                item.SourceLegalRegimeId,
                item.FromGrade,
                item.ToGrade,
                item.FromStep,
                item.ToStep,
                item.TransitionDecisionRef,
                EffectiveDate = item.EffectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                CorrelationId = item.Id,
                SourceSystem = "HR.Movements",
                SchemaVersion = 1,
            };
        await publish.Publish<IPromotionExecuted>(message, p => p.MessageId = PromotionMessageId(item.Id), ct);
        db.AuditLogs.Add(PublishedEventLedger.Entry<IPromotionExecuted>(item.Id, actor, ledgerAction));
    }

    /// <summary>PLAN-74 (P-7): <c>IPromotionExecuted</c> version 2 — the grade codes, the step, the held position and the attempt; the
    /// version 1 numbers sent 0 (kept on the contract, never re-meant).</summary>
    public static object PromotionExecutedV2(
        Guid requestId, Guid executionId, Guid employeeId, string? regime, string decisionRef, DateOnly effectiveDate, string fromGradeCode,
        string toGradeCode, int? step, Guid? heldPositionId, string? heldPositionCode, Guid? tenantId, string sourceSystem) => new
        {
            PromotionRequestId = requestId,
            EmployeeId = employeeId,
            SourceLegalRegimeId = regime,
            FromGrade = 0,
            ToGrade = 0,
            FromStep = 0,
            ToStep = step ?? 0,
            TransitionDecisionRef = decisionRef,
            EffectiveDate = effectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            CorrelationId = requestId,
            SourceSystem = sourceSystem,
            TenantId = tenantId,
            FromGradeCode = fromGradeCode,
            ToGradeCode = toGradeCode,
            GradeStep = step,
            HeldPositionId = heldPositionId,
            HeldPositionCode = heldPositionCode,
            ExecutionId = executionId,
            SchemaVersion = 2,
        };

    /// <summary>
    /// PLAN-74 (P-9): an active delegation ended (closed, or cancelled while active) — staged with the decision, with its deterministic id and
    /// ledger row, so a replay is one message for HR.Core's inbox.
    /// </summary>
    [StagesOutboxMessages]
    public static async Task PublishDelegationEndedAsync(
        MovementsDbContext db, IPublishEndpoint publish, DelegationRequest item, string outcome, Guid? actor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await publish.Publish<IDelegationEnded>(new
        {
            DelegationRequestId = item.Id,
            item.EmployeeId,
            EndedAt = DateTime.UtcNow,
            Outcome = outcome,
            CorrelationId = item.Id,
            SourceSystem = "HR.Movements",
            TenantId = item.TenantId == Guid.Empty ? (Guid?)null : item.TenantId,
        }, p => p.MessageId = DelegationEndedMessageId(item.Id), ct);
        db.AuditLogs.Add(PublishedEventLedger.Entry<IDelegationEnded>(item.Id, actor));
    }

    [StagesOutboxMessages]
    public static async Task PublishDelegationExecutedAsync(
        MovementsDbContext db, IPublishEndpoint publish, DelegationRequest item, Guid? actor,
        string ledgerAction = PublishedEventLedger.Published, CancellationToken ct = default)
    {
        await publish.Publish<IDelegationExecuted>(new
        {
            DelegationRequestId = item.Id,
            item.EmployeeId,
            item.HostOrg,
            StartDate = item.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            EndDate = item.EndDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            CorrelationId = item.Id,
            SourceSystem = "HR.Movements"
        }, p => p.MessageId = DelegationMessageId(item.Id), ct);
        db.AuditLogs.Add(PublishedEventLedger.Entry<IDelegationExecuted>(item.Id, actor, ledgerAction));
    }

    public static Guid PromotionMessageId(Guid promotionRequestId) =>
        DeterministicMessageId.For<IPromotionExecuted>(promotionRequestId);

    public static Guid DelegationMessageId(Guid delegationRequestId) =>
        DeterministicMessageId.For<IDelegationExecuted>(delegationRequestId);

    public static Guid DelegationEndedMessageId(Guid delegationRequestId) =>
        DeterministicMessageId.For<IDelegationEnded>(delegationRequestId);
}
