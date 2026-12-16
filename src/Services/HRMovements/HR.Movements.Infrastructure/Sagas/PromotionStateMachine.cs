using HR.Movements.Domain.Enums;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Messaging;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Movements.Infrastructure.Sagas;

/// <summary>PLAN-74 (P-7): one execution attempt of a promotion (its correlation is the attempt's id), with its agency.</summary>
public class PromotionSagaState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = null!;
    public Guid TenantId { get; set; }
    public Guid PromotionRequestId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateTime ExecutedAt { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public string FromGradeCode { get; set; } = "";
    public string ToGradeCode { get; set; } = "";
    public int? GradeStep { get; set; }
    public string? SourceLegalRegimeId { get; set; }
    public string TransitionDecisionRef { get; set; } = "";
    public Guid? HeldPositionId { get; set; }
    public string? HeldPositionCode { get; set; }
    public string? ApprovedPayGradeCode { get; set; }
    public decimal? ApprovedBaseSalary { get; set; }
    public DateOnly? ApprovedPayStartsFrom { get; set; }
    public string? BusinessCorrelationId { get; set; }
    public string PendingParties { get; set; } = "";
    public string CompletedParties { get; set; } = "";
    public string? LastFaultParty { get; set; }
    public string? LastFaultReason { get; set; }
    public Guid? TimeoutTokenId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class PromotionSagaOptions
{
    public const string SectionName = "Sagas:Promotion";

    /// <summary>Payroll alone: HR.Core records the grade and the position from the final event, which informs and does not act.</summary>
    public string[] MandatoryParties { get; set; } = [ProcessParties.Payroll];

    /// <summary>Minutes Payroll has to acknowledge before an intervention opens (a fraction is allowed: three seconds at least).</summary>
    public double PartyTimeoutMinutes { get; set; } = 30;
}

public record PromotionPartyTimeoutMsg
{
    public Guid ExecutionId { get; init; }
    public string Party { get; init; } = "*";
}

/// <summary>
/// PLAN-74 (P-7): a promotion's execution as a saga with Payroll as its party, the secondment's shapes. Started by the execution through the
/// outbox; Payroll applies the grade and the base through PLAN-73's service and acknowledges; then <c>IPromotionExecuted</c> (version 2)
/// is published with its deterministic message id and its ledger entry, and HR.Movements marks the request executed. A fault or the timeout
/// opens an intervention: resume sends the party's command again, cancel sends the compensation (always to Payroll once its step was sent,
/// acknowledged or not) and leaves the request approved with its hold. A second start of one attempt does nothing.
/// </summary>
public class PromotionStateMachine : MassTransitStateMachine<PromotionSagaState>
{
    public const string TimeoutReason = "انتهت مهلة انتظار إقرار نظام الرواتب لتنفيذ الترفيع";
    public const string StaleStartReason = "بدء تنفيذ لم يعد المحاولة الجارية للطلب أو الطلب لم يعد معتمداً؛ لم يُرسل شيء إلى الرواتب";

    public PromotionStateMachine(IOptions<PromotionSagaOptions> options, SagaMetrics metrics)
    {
        var opts = options.Value;
        var timeout = TimeSpan.FromMinutes(Math.Max(0.05, opts.PartyTimeoutMinutes));
        InstanceState(x => x.CurrentState);

        Event(() => Started, e =>
        {
            e.CorrelateById(ctx => ctx.Message.ExecutionId);
            e.SelectId(ctx => ctx.Message.ExecutionId);
        });
        Event(() => PartyCompleted, e => e.CorrelateById(ctx => ctx.Message.ExecutionId));
        Event(() => PartyFaulted, e => e.CorrelateById(ctx => ctx.Message.ExecutionId));
        Event(() => Resume, e => e.CorrelateById(ctx => ctx.Message.ExecutionId));
        Event(() => Cancel, e => e.CorrelateById(ctx => ctx.Message.ExecutionId));

        Schedule(() => TimeoutSchedule, i => i.TimeoutTokenId, s =>
        {
            s.Delay = timeout;
            s.Received = r =>
            {
                r.CorrelateById(ctx => ctx.Message.ExecutionId);
                r.ConfigureConsumeTopology = false;
            };
        });

        Initially(
            When(Started)
                .Then(ctx =>
                {
                    var m = ctx.Message;
                    ctx.Saga.PromotionRequestId = m.PromotionRequestId;
                    ctx.Saga.EmployeeId = m.EmployeeId;
                    ctx.Saga.ExecutedAt = m.ExecutedAt;
                    ctx.Saga.EffectiveDate = m.EffectiveDate;
                    ctx.Saga.FromGradeCode = m.FromGradeCode;
                    ctx.Saga.ToGradeCode = m.ToGradeCode;
                    ctx.Saga.GradeStep = m.GradeStep;
                    ctx.Saga.SourceLegalRegimeId = m.SourceLegalRegimeId;
                    ctx.Saga.TransitionDecisionRef = m.TransitionDecisionRef;
                    ctx.Saga.HeldPositionId = m.HeldPositionId;
                    ctx.Saga.HeldPositionCode = m.HeldPositionCode;
                    ctx.Saga.ApprovedPayGradeCode = m.ApprovedPayGradeCode;
                    ctx.Saga.ApprovedBaseSalary = m.ApprovedBaseSalary;
                    ctx.Saga.ApprovedPayStartsFrom = m.ApprovedPayStartsFrom;
                    ctx.Saga.BusinessCorrelationId = m.CorrelationId;
                    ctx.Saga.TenantId = m.TenantId ?? Guid.Empty;
                    ctx.Saga.PendingParties = string.Join(',', opts.MandatoryParties);
                    ctx.Saga.CreatedAt = DateTime.UtcNow;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                // Review M3: a start that is no longer the request's current attempt (a later attempt replaced a lost one) or whose request
                // is no longer approved (cancelled after the start was lost) sends nothing to Payroll.
                .IfElseAsync(IsCurrentAttemptAsync,
                    current => current
                        .Then(_ => metrics.Started.Add(1))
                        .ThenAsync(Dispatch)
                        .Schedule(TimeoutSchedule, ctx => new PromotionPartyTimeoutMsg { ExecutionId = ctx.Saga.CorrelationId })
                        .TransitionTo(AwaitingParties),
                    stale => stale
                        .Then(ctx =>
                        {
                            ctx.Saga.LastFaultReason = StaleStartReason;
                            ctx.Saga.UpdatedAt = DateTime.UtcNow;
                        })
                        .TransitionTo(Cancelled)));

        During(AwaitingParties,
            When(PartyCompleted, ctx => !ctx.Message.Compensated)
                .Then(ctx => Mark(ctx.Saga, ctx.Message.Party))
                .IfElse(
                    ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    done => done
                        .Unschedule(TimeoutSchedule)
                        .ThenAsync(PublishFinal)
                        .Then(_ => metrics.Completed.Add(1))
                        .TransitionTo(Completed),
                    _ => _),
            When(PartyFaulted, ctx => !ctx.Message.Compensated)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = ctx.Message.Party;
                    ctx.Saga.LastFaultReason = ctx.Message.Reason;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    metrics.InterventionOpen.Add(1);
                })
                .Unschedule(TimeoutSchedule)
                .ThenAsync(OpenIntervention)
                .TransitionTo(AwaitingIntervention),
            When(TimeoutSchedule.Received)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = ProcessParties.Payroll;
                    ctx.Saga.LastFaultReason = TimeoutReason;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    metrics.TimedOut.Add(1);
                    metrics.InterventionOpen.Add(1);
                })
                .ThenAsync(OpenIntervention)
                .TransitionTo(AwaitingIntervention),
            When(Cancel)
                .Unschedule(TimeoutSchedule)
                .ThenAsync(StartCompensation)
                .TransitionTo(Compensating),
            Ignore(PartyCompleted, ctx => ctx.Message.Compensated),
            Ignore(PartyFaulted, ctx => ctx.Message.Compensated),
            Ignore(Started),
            Ignore(Resume));

        During(AwaitingIntervention,
            When(Resume)
                .ThenAsync(Dispatch)
                .Schedule(TimeoutSchedule, ctx => new PromotionPartyTimeoutMsg { ExecutionId = ctx.Saga.CorrelationId })
                .TransitionTo(AwaitingParties),
            When(Cancel)
                .ThenAsync(StartCompensation)
                .TransitionTo(Compensating),
            Ignore(Started),
            Ignore(PartyCompleted),
            Ignore(PartyFaulted));

        During(Compensating,
            When(PartyCompleted, ctx => ctx.Message.Compensated)
                .Then(ctx =>
                {
                    Mark(ctx.Saga, ctx.Message.Party);
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                .If(ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    then => then
                        .Then(_ => metrics.Compensated.Add(1))
                        .TransitionTo(Cancelled)),
            When(PartyFaulted, ctx => ctx.Message.Compensated)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = ctx.Message.Party;
                    ctx.Saga.LastFaultReason = ctx.Message.Reason;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                .ThenAsync(OpenIntervention)
                .TransitionTo(AwaitingIntervention),
            Ignore(PartyCompleted, ctx => !ctx.Message.Compensated),
            Ignore(PartyFaulted, ctx => !ctx.Message.Compensated),
            Ignore(Started),
            Ignore(Resume),
            Ignore(Cancel));

        During(Completed, Ignore(Started), Ignore(PartyCompleted), Ignore(PartyFaulted), Ignore(Resume), Ignore(Cancel));
        During(Cancelled, Ignore(Started), Ignore(PartyCompleted), Ignore(PartyFaulted), Ignore(Resume), Ignore(Cancel));
    }

    public State AwaitingParties { get; private set; } = null!;
    public State AwaitingIntervention { get; private set; } = null!;
    public State Compensating { get; private set; } = null!;
    public State Completed { get; private set; } = null!;
    public State Cancelled { get; private set; } = null!;
    public Event<IStartPromotionSaga> Started { get; private set; } = null!;
    public Event<IPromotionPartyCompleted> PartyCompleted { get; private set; } = null!;
    public Event<IPromotionPartyFaulted> PartyFaulted { get; private set; } = null!;
    public Event<IResumePromotionSaga> Resume { get; private set; } = null!;
    public Event<ICancelPromotionSaga> Cancel { get; private set; } = null!;
    public Schedule<PromotionSagaState, PromotionPartyTimeoutMsg> TimeoutSchedule { get; private set; } = null!;

    /// <summary>The states in which an attempt is still running (its request cannot be executed again or cancelled from its page).</summary>
    public static readonly IReadOnlyList<string> RunningStates = ["AwaitingParties", "AwaitingIntervention", "Compensating"];

    private static void Mark(PromotionSagaState saga, string party)
    {
        var pending = Split(saga.PendingParties).Where(p => !string.Equals(p, party, StringComparison.OrdinalIgnoreCase)).ToList();
        var completed = Split(saga.CompletedParties);
        if (!completed.Contains(party, StringComparer.OrdinalIgnoreCase))
            completed.Add(party);
        saga.PendingParties = string.Join(',', pending);
        saga.CompletedParties = string.Join(',', completed);
    }

    private static List<string> Split(string v) =>
        string.IsNullOrWhiteSpace(v) ? [] : v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static Task PublishParty(BehaviorContext<PromotionSagaState> ctx, string party, bool compensate) =>
        ctx.Publish<IExecutePromotionParty>(new
        {
            ctx.Saga.PromotionRequestId,
            ExecutionId = ctx.Saga.CorrelationId,
            ctx.Saga.EmployeeId,
            Party = party,
            ctx.Saga.ExecutedAt,
            ctx.Saga.EffectiveDate,
            ctx.Saga.FromGradeCode,
            ctx.Saga.ToGradeCode,
            ctx.Saga.ApprovedPayGradeCode,
            ctx.Saga.ApprovedBaseSalary,
            ctx.Saga.ApprovedPayStartsFrom,
            CorrelationId = ctx.Saga.BusinessCorrelationId,
            TenantId = ctx.Saga.TenantId == Guid.Empty ? (Guid?)null : ctx.Saga.TenantId,
            Compensate = compensate,
        });

    /// <summary>Review M3: whether the start is the request's current attempt and the request is still approved (same database, read).</summary>
    private static async Task<bool> IsCurrentAttemptAsync(BehaviorContext<PromotionSagaState, IStartPromotionSaga> ctx)
    {
        var request = await ctx.GetServiceOrCreateInstance<MovementsDbContext>().PromotionRequests.AsNoTracking()
            .Where(r => r.Id == ctx.Message.PromotionRequestId)
            .Select(r => new { r.ExecutionId, r.Status, r.IsCancelled })
            .FirstOrDefaultAsync(ctx.CancellationToken);
        return request is { IsCancelled: false, Status: PromotionRequestStatus.Approved } && request.ExecutionId == ctx.Message.ExecutionId;
    }

    private static async Task Dispatch(BehaviorContext<PromotionSagaState> ctx)
    {
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        foreach (var party in Split(ctx.Saga.PendingParties))
            await PublishParty(ctx, party, compensate: false);
    }

    /// <summary>
    /// Every party whose step was sent is compensated, acknowledged or not (PLAN-73's finding): Payroll's compensation finds the applied change
    /// and undoes it, or records that nothing was applied so a late command applies nothing.
    /// </summary>
    private static async Task StartCompensation(BehaviorContext<PromotionSagaState> ctx)
    {
        var parties = Split(ctx.Saga.CompletedParties).Concat(Split(ctx.Saga.PendingParties))
            .Distinct(StringComparer.OrdinalIgnoreCase).Reverse().ToList();
        ctx.Saga.PendingParties = string.Join(',', parties);
        ctx.Saga.CompletedParties = "";
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        foreach (var party in parties)
            await PublishParty(ctx, party, compensate: true);
    }

    /// <summary>
    /// The final event, version 2, with the deterministic message id of PLAN-40 and its ledger entry staged in the saga's own save. It informs:
    /// HR.Movements marks the request executed, HR.Core records the grade and the position, Payroll checks its row and applies nothing.
    /// </summary>
    private static async Task PublishFinal(BehaviorContext<PromotionSagaState> ctx)
    {
        var s = ctx.Saga;
        await ctx.Publish<IPromotionExecuted>(MovementExecutedEvents.PromotionExecutedV2(
            s.PromotionRequestId, s.CorrelationId, s.EmployeeId, s.SourceLegalRegimeId, s.TransitionDecisionRef, s.EffectiveDate,
            s.FromGradeCode, s.ToGradeCode, s.GradeStep, s.HeldPositionId, s.HeldPositionCode, s.TenantId == Guid.Empty ? null : s.TenantId,
            "PromotionSaga"), p => p.MessageId = MovementExecutedEvents.PromotionMessageId(s.PromotionRequestId));
        var ledger = PublishedEventLedger.Entry<IPromotionExecuted>(s.PromotionRequestId, null);
        ledger.TenantId = s.TenantId;
        ctx.GetServiceOrCreateInstance<MovementsDbContext>().AuditLogs.Add(ledger);
    }

    private static Task OpenIntervention(BehaviorContext<PromotionSagaState> ctx) =>
        ctx.Publish<IProcessInterventionRequested>(new
        {
            SagaType = SagaTypeNames.Promotion,
            CorrelationId = ctx.Saga.CorrelationId,
            Reason = ctx.Saga.LastFaultReason ?? "تعثر تنفيذ الترفيع",
            FailedParty = ctx.Saga.LastFaultParty,
            TenantId = ctx.Saga.TenantId == Guid.Empty ? (Guid?)null : ctx.Saga.TenantId,
        });
}
