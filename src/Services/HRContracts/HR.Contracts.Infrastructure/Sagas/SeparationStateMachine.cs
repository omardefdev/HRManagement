using System.Text.Json;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Infrastructure.Sagas;

public class SeparationSagaState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = null!;
    public Guid TenantId { get; set; }
    public Guid SeparationRecordId { get; set; }
    public Guid EmployeeId { get; set; }
    public string SeparationType { get; set; } = "";
    public DateTime EffectiveDate { get; set; }
    public Guid? ContractId { get; set; }
    public int RemainingLeaveDays { get; set; }
    public string? SourceLegalRegimeId { get; set; }
    public string? PayrollRegimeCode { get; set; }
    public string? BusinessCorrelationId { get; set; }
    public string PendingParties { get; set; } = "";
    public string CompletedParties { get; set; } = "";
    public string? LastFaultParty { get; set; }
    public string? LastFaultReason { get; set; }
    public Guid? TimeoutTokenId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[]? RowVersion { get; set; }

    /// <summary>
    /// PLAN-63 (§2): set by the cancel's <c>StartCompensation</c> and kept across interventions: the saga then takes compensation
    /// acknowledgements only, a resume sends <c>Compensate = true</c>, and its end is <c>Cancelled</c>. Never reset.
    /// </summary>
    public bool IsCompensating { get; set; }

    /// <summary>
    /// PLAN-63 (P-5): true for a saga this release started, whose parties mark what they change. A saga started before (false, the
    /// migration's default) is never compensated by the new rules: a cancel that reaches it opens «فصل سابق لـ PLAN-63 — تعويض يدوي».
    /// </summary>
    public bool CompensatesByMarker { get; set; }

    /// <summary>PLAN-63 (§1): the record's decision number (<c>DEC-SEP-YYYY-#####</c>), sent to every party.</summary>
    public string? DecisionNumber { get; set; }

    /// <summary>PLAN-64 (§1): the execution's service snapshot, sent to every party (Payroll settles with it). Null for a saga started
    /// before this release.</summary>
    public DateTime? ServiceStartDate { get; set; }
    public int? ServiceInterruptionDays { get; set; }
    public decimal? LeaveDaysBalance { get; set; }
    public string? LeaveBalanceBasis { get; set; }
}

public sealed class SeparationSagaOptions
{
    public const string SectionName = "Sagas:Separation";
    /// <summary>
    /// The parties every separation waits for. PLAN-63 (§3): HR.Contracts is the first (it closes the leaver's pending requests and gives
    /// back the contract the execution ended); PLAN-62 (§4): HR.Health the ninth. The list is also written out in
    /// HR.Contracts.Web/appsettings.json (<c>Sagas:Separation:MandatoryParties</c>). A saga already running keeps the list it started with.
    /// </summary>
    public string[] MandatoryParties { get; set; } =
    [
        ProcessParties.Contracts,
        ProcessParties.Payroll,
        ProcessParties.HrCore,
        ProcessParties.IdCard,
        ProcessParties.AuthDirectory,
        ProcessParties.AdminLogistics,
        ProcessParties.ItInfra,
        ProcessParties.Archive,
        ProcessParties.Health
    ];

    /// <summary>How long the saga waits for its parties, executing or compensating, before an intervention opens.</summary>
    public int PartyTimeoutMinutes { get; set; } = 30;

    /// <summary>
    /// PLAN-63 (§2, risk 4): parties whose deployed service is older than this release and acknowledges a compensation without the
    /// <c>Compensated</c> flag. While compensating, such a party's acknowledgement counts as its compensation's; every use is logged.
    /// Empty by default.
    /// </summary>
    public string[] LegacyCompensationAckParties { get; set; } = [];
}

/// <summary>
/// INT-003 / FUN-002: the separation's process manager. PLAN-63 (§2): it keeps its mode (<see cref="SeparationSagaState.IsCompensating"/>)
/// across interventions; takes an acknowledgement in its own mode only; records a late acknowledgement while waiting for an intervention
/// and ends by its mode when nothing is left; answers an execution acknowledged after its cancel with that party's compensation (a command
/// held behind the cancel, AC-SEP-62g); times out a compensation as it times out an execution; and tells the record its end — completed
/// (<c>Success</c>) or cancelled (<c>Cancelled</c>). No <c>ISeparationCompleted</c> goes out from a compensation or after it.
/// </summary>
public class SeparationStateMachine : MassTransitStateMachine<SeparationSagaState>
{
    public const string LegacySagaReason = "فصل سابق لـ PLAN-63 — تعويض يدوي";
    public const string TimeoutReason = "انتهت مهلة انتظار إقرار الطرف";
    public const string CompensationTimeoutReason = "انتهت مهلة انتظار إقرار التعويض";
    public const string LateCompensationFaultReason = "تعذر تعويض تنفيذ وصل بعد إلغاء الفصل";

    private readonly ILogger<SeparationStateMachine> _logger;
    private readonly HashSet<string> _legacyCompensationAckParties;

    public SeparationStateMachine(
        IOptions<SeparationSagaOptions> options,
        ILogger<SeparationStateMachine> logger,
        SagaMetrics metrics)
    {
        var opts = options.Value;
        _logger = logger;
        _legacyCompensationAckParties = new HashSet<string>(
            (opts.LegacyCompensationAckParties ?? []).Where(p => !string.IsNullOrWhiteSpace(p)), StringComparer.OrdinalIgnoreCase);
        var timeout = TimeSpan.FromMinutes(Math.Max(1, opts.PartyTimeoutMinutes));
        // PLAN-62: the configuration binder appends Sagas:Separation:MandatoryParties to the defaults; each party is waited for once.
        var mandatoryParties = string.Join(',', opts.MandatoryParties.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase));

        InstanceState(x => x.CurrentState);

        Event(() => Started, e =>
        {
            e.CorrelateById(ctx => ctx.Message.SeparationRecordId);
            e.SelectId(ctx => ctx.Message.SeparationRecordId);
        });
        Event(() => PartyCompleted, e => e.CorrelateById(ctx => ctx.Message.SeparationRecordId));
        Event(() => PartyFaulted, e => e.CorrelateById(ctx => ctx.Message.SeparationRecordId));
        Event(() => Resume, e => e.CorrelateById(ctx => ctx.Message.SeparationRecordId));
        // PLAN-63 (P-5): a cancel published right after the execution can reach the saga before its start (the bus runs up to eight
        // messages of the endpoint at once): it is redelivered until the start has created the instance, never dropped.
        Event(() => Cancel, e =>
        {
            e.CorrelateById(ctx => ctx.Message.SeparationRecordId);
            e.OnMissingInstance(m => m.Redeliver(r =>
            {
                r.Interval(10, TimeSpan.FromSeconds(3));
                r.OnRedeliveryLimitReached(n => n.Fault());
            }));
        });

        Schedule(() => TimeoutSchedule, instance => instance.TimeoutTokenId, s =>
        {
            s.Delay = timeout;
            s.Received = r =>
            {
                r.CorrelateById(ctx => ctx.Message.SeparationRecordId);
                r.ConfigureConsumeTopology = false;
            };
        });

        Initially(
            When(Started)
                .Then(ctx =>
                {
                    ctx.Saga.SeparationRecordId = ctx.Message.SeparationRecordId;
                    ctx.Saga.EmployeeId = ctx.Message.EmployeeId;
                    ctx.Saga.SeparationType = ctx.Message.SeparationType;
                    ctx.Saga.EffectiveDate = ctx.Message.EffectiveDate;
                    ctx.Saga.ContractId = ctx.Message.ContractId;
                    ctx.Saga.RemainingLeaveDays = ctx.Message.RemainingLeaveDays;
                    ctx.Saga.SourceLegalRegimeId = ctx.Message.SourceLegalRegimeId;
                    ctx.Saga.PayrollRegimeCode = ctx.Message.PayrollRegimeCode;
                    ctx.Saga.DecisionNumber = ctx.Message.DecisionNumber;
                    ctx.Saga.ServiceStartDate = ctx.Message.ServiceStartDate;
                    ctx.Saga.ServiceInterruptionDays = ctx.Message.ServiceInterruptionDays;
                    ctx.Saga.LeaveDaysBalance = ctx.Message.LeaveDaysBalance;
                    ctx.Saga.LeaveBalanceBasis = ctx.Message.LeaveBalanceBasis;
                    ctx.Saga.BusinessCorrelationId = ctx.Message.CorrelationId;
                    ctx.Saga.TenantId = ctx.Message.TenantId ?? Guid.Empty;
                    ctx.Saga.PendingParties = mandatoryParties;
                    ctx.Saga.CompletedParties = "";
                    ctx.Saga.IsCompensating = false;
                    ctx.Saga.CompensatesByMarker = true;
                    ctx.Saga.CreatedAt = DateTime.UtcNow;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    metrics.Started.Add(1);
                    logger.LogInformation(
                        "Separation saga started {SeparationRecordId} parties={Parties}",
                        ctx.Saga.SeparationRecordId, ctx.Saga.PendingParties);
                })
                .ThenAsync(ctx => DispatchPendingParties(ctx, compensate: false))
                .Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga))
                .TransitionTo(AwaitingParties));

        During(AwaitingParties,
            When(PartyCompleted, ctx => !IsCompensationAck(ctx.Saga, ctx.Message))
                .Then(ctx =>
                {
                    MarkCompleted(ctx.Saga, ctx.Message.Party);
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    logger.LogInformation(
                        "Separation party completed {Party} for {Id}; pending={Pending}",
                        ctx.Message.Party, ctx.Saga.SeparationRecordId, ctx.Saga.PendingParties);
                })
                .IfElse(
                    ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    completed => completed
                        .Unschedule(TimeoutSchedule)
                        .ThenAsync(PublishFinalCompleted)
                        .Then(_ => metrics.Completed.Add(1))
                        .TransitionTo(Completed),
                    stillWaiting => stillWaiting),
            When(PartyCompleted, ctx => IsCompensationAck(ctx.Saga, ctx.Message))
                .Then(ctx => LogWrongMode(ctx.Saga, ctx.Message.Party, "compensation acknowledgement while executing")),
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
            When(PartyFaulted, ctx => ctx.Message.Compensated)
                .Then(ctx => LogWrongMode(ctx.Saga, ctx.Message.Party, "compensation fault while executing")),
            When(TimeoutSchedule.Received)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = PendingForIntervention(ctx.Saga);
                    ctx.Saga.LastFaultReason = TimeoutReason;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    metrics.TimedOut.Add(1);
                    metrics.InterventionOpen.Add(1);
                })
                .ThenAsync(OpenIntervention)
                .TransitionTo(AwaitingIntervention),
            When(Cancel, ctx => !ctx.Saga.CompensatesByMarker)
                .Unschedule(TimeoutSchedule)
                .ThenAsync(OpenLegacyIntervention)
                .TransitionTo(AwaitingIntervention),
            When(Cancel, ctx => ctx.Saga.CompensatesByMarker)
                .Unschedule(TimeoutSchedule)
                .ThenAsync(StartCompensation)
                .IfElse(
                    ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    none => none.ThenAsync(PublishCancelled).Then(_ => metrics.Compensated.Add(1)).TransitionTo(Cancelled),
                    some => some.Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga)).TransitionTo(Compensating)),
            Ignore(Resume));

        During(AwaitingIntervention,
            // A resume keeps the mode: a compensation goes on (Compensate = true), never the separation.
            When(Resume)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultReason = null;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                .IfElse(
                    ctx => ctx.Saga.IsCompensating,
                    compensating => compensating.IfElse(
                        ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                        nothingLeft => nothingLeft.ThenAsync(PublishCancelled).Then(_ => metrics.Compensated.Add(1)).TransitionTo(Cancelled),
                        resend => resend
                            .ThenAsync(ctx => DispatchPendingParties(ctx, compensate: true))
                            .Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga))
                            .TransitionTo(Compensating)),
                    executing => executing.IfElse(
                        ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                        nothingLeft => nothingLeft.ThenAsync(PublishFinalCompleted).Then(_ => metrics.Completed.Add(1)).TransitionTo(Completed),
                        resend => resend
                            .ThenAsync(ctx => DispatchPendingParties(ctx, compensate: false))
                            .Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga))
                            .TransitionTo(AwaitingParties))),
            // A second cancel while compensating (the record's command after a compensation's fault) goes on with the compensation.
            When(Cancel, ctx => ctx.Saga.IsCompensating)
                .IfElse(
                    ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    nothingLeft => nothingLeft.ThenAsync(PublishCancelled).Then(_ => metrics.Compensated.Add(1)).TransitionTo(Cancelled),
                    resend => resend
                        .ThenAsync(ctx => DispatchPendingParties(ctx, compensate: true))
                        .Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga))
                        .TransitionTo(Compensating)),
            When(Cancel, ctx => !ctx.Saga.IsCompensating && !ctx.Saga.CompensatesByMarker)
                .ThenAsync(OpenLegacyIntervention),
            When(Cancel, ctx => !ctx.Saga.IsCompensating && ctx.Saga.CompensatesByMarker)
                .ThenAsync(StartCompensation)
                .IfElse(
                    ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    none => none.ThenAsync(PublishCancelled).Then(_ => metrics.Compensated.Add(1)).TransitionTo(Cancelled),
                    some => some.Schedule(TimeoutSchedule, ctx => TimeoutMessage(ctx.Saga)).TransitionTo(Compensating)),
            // A late acknowledgement in the saga's mode is recorded; when nothing is left the saga ends by its mode (the intervention it
            // leaves is closed by the finalized consumer).
            When(PartyCompleted, ctx => IsCompensationAck(ctx.Saga, ctx.Message) == ctx.Saga.IsCompensating)
                .Then(ctx =>
                {
                    MarkCompleted(ctx.Saga, ctx.Message.Party);
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    logger.LogInformation(
                        "Separation {Id}: late acknowledgement of {Party} recorded while waiting for an intervention; pending={Pending}",
                        ctx.Saga.SeparationRecordId, ctx.Message.Party, ctx.Saga.PendingParties);
                })
                .If(ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    nothingLeft => nothingLeft.IfElse(
                        ctx => ctx.Saga.IsCompensating,
                        compensated => compensated.ThenAsync(PublishCancelled).Then(_ => metrics.Compensated.Add(1)).TransitionTo(Cancelled),
                        completed => completed.ThenAsync(PublishFinalCompleted).Then(_ => metrics.Completed.Add(1)).TransitionTo(Completed))),
            // An execution acknowledged while compensating ran after the cancel: answered with its compensation, which the cancel waits for.
            When(PartyCompleted, ctx => ctx.Saga.IsCompensating && !IsCompensationAck(ctx.Saga, ctx.Message))
                .ThenAsync(CompensateStaleExecution),
            When(PartyCompleted, ctx => !ctx.Saga.IsCompensating && IsCompensationAck(ctx.Saga, ctx.Message))
                .Then(ctx => LogWrongMode(ctx.Saga, ctx.Message.Party, "compensation acknowledgement while executing")),
            // PLAN-63 (review): Auth.Directory's execution may have taken the roles before its fault (Keycloak is not transactional): one
            // that faults after the cancel is answered with its compensation, limited to its own snapshot, which the cancel waits for.
            When(PartyFaulted, ctx => ctx.Saga.IsCompensating && !ctx.Message.Compensated && IsAuthDirectory(ctx.Message.Party))
                .ThenAsync(CompensateFaultedExecution),
            When(PartyFaulted, ctx => !(ctx.Saga.IsCompensating && !ctx.Message.Compensated && IsAuthDirectory(ctx.Message.Party)))
                .Then(ctx => logger.LogWarning(
                    "Separation {Id}: {Party} faulted while an intervention is open; left to the intervention.",
                    ctx.Saga.SeparationRecordId, ctx.Message.Party)),
            Ignore(TimeoutSchedule.Received));

        During(Compensating,
            When(PartyCompleted, ctx => IsCompensationAck(ctx.Saga, ctx.Message))
                .Then(ctx =>
                {
                    MarkCompleted(ctx.Saga, ctx.Message.Party);
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                .If(ctx => string.IsNullOrWhiteSpace(ctx.Saga.PendingParties),
                    then => then
                        .Unschedule(TimeoutSchedule)
                        .ThenAsync(PublishCancelled)
                        .Then(_ => metrics.Compensated.Add(1))
                        .TransitionTo(Cancelled)),
            When(PartyCompleted, ctx => !IsCompensationAck(ctx.Saga, ctx.Message))
                .ThenAsync(CompensateStaleExecution),
            When(PartyFaulted, ctx => ctx.Message.Compensated || IsLegacyParty(ctx.Message.Party))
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
            When(PartyFaulted, ctx => !ctx.Message.Compensated && !IsLegacyParty(ctx.Message.Party) && IsAuthDirectory(ctx.Message.Party))
                .ThenAsync(CompensateFaultedExecution),
            When(PartyFaulted, ctx => !ctx.Message.Compensated && !IsLegacyParty(ctx.Message.Party) && !IsAuthDirectory(ctx.Message.Party))
                .Then(ctx => logger.LogInformation(
                    "Separation {Id}: {Party}'s execution faulted after the cancel; it rolled its work back, nothing to compensate.",
                    ctx.Saga.SeparationRecordId, ctx.Message.Party)),
            When(TimeoutSchedule.Received)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = PendingForIntervention(ctx.Saga);
                    ctx.Saga.LastFaultReason = CompensationTimeoutReason;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                    metrics.TimedOut.Add(1);
                    metrics.InterventionOpen.Add(1);
                })
                .ThenAsync(OpenIntervention)
                .TransitionTo(AwaitingIntervention),
            Ignore(Resume),
            Ignore(Cancel));

        During(Completed,
            Ignore(PartyCompleted),
            Ignore(PartyFaulted),
            Ignore(Resume),
            Ignore(Cancel),
            Ignore(TimeoutSchedule.Received));

        During(Cancelled,
            // A command held behind the cancel ran after the end: its execution is answered with its compensation (AC-SEP-62g).
            When(PartyCompleted, ctx => !ctx.Message.Compensated && !IsLegacyParty(ctx.Message.Party))
                .ThenAsync(ctx => PublishPartyCommand(ctx, ctx.Message.Party, compensate: true))
                .Then(ctx => logger.LogWarning(
                    "Separation {Id}: {Party} executed after the separation was cancelled; its compensation was sent.",
                    ctx.Saga.SeparationRecordId, ctx.Message.Party)),
            When(PartyCompleted, ctx => ctx.Message.Compensated || IsLegacyParty(ctx.Message.Party))
                .Then(ctx => logger.LogInformation(
                    "Separation {Id}: {Party}'s compensation acknowledged after the end ({Evidence}).",
                    ctx.Saga.SeparationRecordId, ctx.Message.Party, ctx.Message.EvidenceRef)),
            // That late compensation's fault is shown to a person: the record is cancelled already, nothing else would tell.
            When(PartyFaulted, ctx => ctx.Message.Compensated)
                .Then(ctx =>
                {
                    ctx.Saga.LastFaultParty = ctx.Message.Party;
                    ctx.Saga.LastFaultReason = $"{LateCompensationFaultReason}: {ctx.Message.Reason}";
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                })
                .ThenAsync(OpenIntervention),
            When(PartyFaulted, ctx => !ctx.Message.Compensated && IsAuthDirectory(ctx.Message.Party))
                .ThenAsync(ctx => PublishPartyCommand(ctx, ctx.Message.Party, compensate: true))
                .Then(ctx => logger.LogWarning(
                    "Separation {Id}: Auth.Directory's execution faulted after the end; its compensation was sent (its snapshot only).",
                    ctx.Saga.SeparationRecordId)),
            When(PartyFaulted, ctx => !ctx.Message.Compensated && !IsAuthDirectory(ctx.Message.Party))
                .Then(ctx => logger.LogInformation(
                    "Separation {Id}: {Party}'s execution faulted after the cancel; nothing to compensate.",
                    ctx.Saga.SeparationRecordId, ctx.Message.Party)),
            // PLAN-63 (review): that late compensation's intervention is resumed by a person once the party is fixed: its compensation is
            // sent again (the record stays Cancelled).
            When(Resume, ctx => HasFaultedParty(ctx.Saga))
                .ThenAsync(async ctx =>
                {
                    foreach (var party in Split(ctx.Saga.LastFaultParty!))
                        await PublishPartyCommand(ctx, party, compensate: true);
                    ctx.Saga.LastFaultReason = null;
                    ctx.Saga.UpdatedAt = DateTime.UtcNow;
                }),
            When(Resume, ctx => !HasFaultedParty(ctx.Saga))
                .Then(ctx => logger.LogInformation("Separation {Id}: resumed after its end with nothing to send again.", ctx.Saga.SeparationRecordId)),
            Ignore(Cancel),
            Ignore(TimeoutSchedule.Received));
    }

    public State AwaitingParties { get; private set; } = null!;
    public State AwaitingIntervention { get; private set; } = null!;
    public State Compensating { get; private set; } = null!;
    public State Completed { get; private set; } = null!;
    public State Cancelled { get; private set; } = null!;

    public Event<IStartSeparationSaga> Started { get; private set; } = null!;
    public Event<ISeparationPartyCompleted> PartyCompleted { get; private set; } = null!;
    public Event<ISeparationPartyFaulted> PartyFaulted { get; private set; } = null!;
    public Event<IResumeSeparationSaga> Resume { get; private set; } = null!;
    public Event<ICancelSeparationSaga> Cancel { get; private set; } = null!;
    public Schedule<SeparationSagaState, SeparationPartyTimeoutMsg> TimeoutSchedule { get; private set; } = null!;

    private bool IsLegacyParty(string? party) => party is not null && _legacyCompensationAckParties.Contains(party);

    /// <summary>
    /// Whether <paramref name="message"/> acknowledges a compensation: its flag, or — while compensating — a party listed in
    /// <c>LegacyCompensationAckParties</c> (an older service), each use logged.
    /// </summary>
    private bool IsCompensationAck(SeparationSagaState saga, ISeparationPartyCompleted message)
    {
        if (message.Compensated)
            return true;
        if (saga.IsCompensating && IsLegacyParty(message.Party))
        {
            _logger.LogWarning(
                "Separation {Id}: {Party} acknowledged without the Compensated flag; counted as its compensation " +
                "(Sagas:Separation:LegacyCompensationAckParties).",
                saga.SeparationRecordId, message.Party);
            return true;
        }

        return false;
    }

    private void LogWrongMode(SeparationSagaState saga, string party, string what) =>
        _logger.LogWarning("Separation {Id}: {Party}'s {What} ignored (the saga's mode is {Mode}).",
            saga.SeparationRecordId, party, what, saga.IsCompensating ? "compensating" : "executing");

    private static SeparationPartyTimeoutMsg TimeoutMessage(SeparationSagaState saga) =>
        new() { SeparationRecordId = saga.SeparationRecordId, Party = "*" };

    private static string PendingForIntervention(SeparationSagaState saga)
    {
        var pending = string.IsNullOrWhiteSpace(saga.PendingParties) ? "*" : saga.PendingParties;
        return pending.Length <= 100 ? pending : pending[..100];
    }

    private static void MarkCompleted(SeparationSagaState saga, string party)
    {
        var pending = Split(saga.PendingParties).Where(p => !string.Equals(p, party, StringComparison.OrdinalIgnoreCase)).ToList();
        var completed = Split(saga.CompletedParties);
        if (!completed.Contains(party, StringComparer.OrdinalIgnoreCase))
            completed.Add(party);
        saga.PendingParties = string.Join(',', pending);
        saga.CompletedParties = string.Join(',', completed);
    }

    private static void MarkPending(SeparationSagaState saga, string party)
    {
        var pending = Split(saga.PendingParties);
        if (!pending.Contains(party, StringComparer.OrdinalIgnoreCase))
            pending.Add(party);
        saga.PendingParties = string.Join(',', pending);
        saga.CompletedParties = string.Join(',', Split(saga.CompletedParties)
            .Where(p => !string.Equals(p, party, StringComparison.OrdinalIgnoreCase)));
    }

    private static List<string> Split(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static async Task DispatchPendingParties(BehaviorContext<SeparationSagaState> ctx, bool compensate)
    {
        foreach (var party in Split(ctx.Saga.PendingParties))
            await PublishPartyCommand(ctx, party, compensate);
    }

    private static Task PublishPartyCommand(BehaviorContext<SeparationSagaState> ctx, string party, bool compensate) =>
        ctx.Publish<IExecuteSeparationParty>(new
        {
            ctx.Saga.SeparationRecordId,
            ctx.Saga.EmployeeId,
            Party = party,
            ctx.Saga.SeparationType,
            ctx.Saga.EffectiveDate,
            ctx.Saga.ContractId,
            CorrelationId = ctx.Saga.BusinessCorrelationId,
            TenantId = ctx.Saga.TenantId == Guid.Empty ? (Guid?)null : ctx.Saga.TenantId,
            Compensate = compensate,
            RemainingLeaveDays = ctx.Saga.RemainingLeaveDays,
            ctx.Saga.SourceLegalRegimeId,
            ctx.Saga.PayrollRegimeCode,
            ctx.Saga.DecisionNumber,
            ctx.Saga.ServiceStartDate,
            ctx.Saga.ServiceInterruptionDays,
            ctx.Saga.LeaveDaysBalance,
            ctx.Saga.LeaveBalanceBasis,
            SchemaVersion = 4
        });

    /// <summary>
    /// An execution acknowledged after the cancel (its command was held behind it): its compensation is sent and waited for — the party is
    /// pending again until it acknowledges the compensation.
    /// </summary>
    private async Task CompensateStaleExecution(BehaviorContext<SeparationSagaState, ISeparationPartyCompleted> ctx)
    {
        var party = ctx.Message.Party;
        MarkPending(ctx.Saga, party);
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        _logger.LogWarning(
            "Separation {Id}: {Party} executed after the cancel; its compensation was sent and is waited for.",
            ctx.Saga.SeparationRecordId, party);
        await PublishPartyCommand(ctx, party, compensate: true);
    }

    private static bool HasFaultedParty(SeparationSagaState saga) =>
        !string.IsNullOrWhiteSpace(saga.LastFaultParty) && saga.LastFaultParty != "*";

    private static bool IsAuthDirectory(string? party) =>
        string.Equals(party, ProcessParties.AuthDirectory, StringComparison.OrdinalIgnoreCase);

    /// <summary>Auth.Directory's execution faulted after the cancel: its compensation (its own snapshot only) is sent and waited for.</summary>
    private async Task CompensateFaultedExecution(BehaviorContext<SeparationSagaState, ISeparationPartyFaulted> ctx)
    {
        var party = ctx.Message.Party;
        MarkPending(ctx.Saga, party);
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        _logger.LogWarning(
            "Separation {Id}: {Party}'s execution faulted after the cancel (it may have taken roles first); its compensation was sent.",
            ctx.Saga.SeparationRecordId, party);
        await PublishPartyCommand(ctx, party, compensate: true);
    }

    private static async Task PublishFinalCompleted(BehaviorContext<SeparationSagaState> ctx)
    {
        // PLAN-63 (§2, rule 3): only the execution's end publishes the completion; a compensating saga never reaches here.
        if (ctx.Saga.IsCompensating)
            throw new InvalidOperationException("A compensating separation saga never publishes ISeparationCompleted.");

        await ctx.Publish<ISeparationCompleted>(new
        {
            ctx.Saga.EmployeeId,
            SeparationType = ctx.Saga.SeparationType,
            EffectiveDate = ctx.Saga.EffectiveDate,
            OccurredAt = DateTime.UtcNow,
            CorrelationId = ctx.Saga.BusinessCorrelationId,
            SourceSystem = "SeparationSaga",
            ctx.Saga.ContractId,
            SeparationRecordId = ctx.Saga.SeparationRecordId,
            TenantId = ctx.Saga.TenantId == Guid.Empty ? (Guid?)null : ctx.Saga.TenantId,
            ctx.Saga.SourceLegalRegimeId,
            ctx.Saga.PayrollRegimeCode,
            // PLAN-62 (§4): the contract's version is on the wire, explicitly (an anonymous object without it carries none).
            SchemaVersion = 3
        });

        await ctx.Publish<ISeparationSagaFinalized>(new
        {
            SeparationRecordId = ctx.Saga.SeparationRecordId,
            Success = true,
            Cancelled = false
        });
    }

    /// <summary>PLAN-63 (§2): the compensation's end tells the record (and its transaction) that the separation is cancelled.</summary>
    private static Task PublishCancelled(BehaviorContext<SeparationSagaState> ctx) =>
        ctx.Publish<ISeparationSagaFinalized>(new
        {
            SeparationRecordId = ctx.Saga.SeparationRecordId,
            Success = false,
            Cancelled = true
        });

    private static async Task OpenIntervention(BehaviorContext<SeparationSagaState> ctx)
    {
        await ctx.Publish<IProcessInterventionRequested>(new
        {
            SagaType = SagaTypeNames.Separation,
            CorrelationId = ctx.Saga.SeparationRecordId,
            Reason = Truncate(ctx.Saga.LastFaultReason ?? "تعثر رحلة الفصل", 200),
            FailedParty = ctx.Saga.LastFaultParty,
            TenantId = ctx.Saga.TenantId == Guid.Empty ? (Guid?)null : ctx.Saga.TenantId
        });
    }

    /// <summary>A saga started before this release: nothing is compensated by the new rules; a person undoes it by hand.</summary>
    private async Task OpenLegacyIntervention(BehaviorContext<SeparationSagaState> ctx)
    {
        ctx.Saga.LastFaultParty = null;
        ctx.Saga.LastFaultReason = LegacySagaReason;
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        _logger.LogWarning("Separation {Id}: a saga started before PLAN-63 was asked to cancel; an intervention opened.", ctx.Saga.SeparationRecordId);
        await OpenIntervention(ctx);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>
    /// The cancel: the parties that completed are compensated in reverse order of completion. PLAN-62 (§1): an Auth.Directory party that
    /// faulted may have taken roles before its fault, so it is compensated too — since PLAN-63's review, whenever it is a party. PLAN-63 (P-9): HR.Contracts always is — the execution
    /// command ended the contract before any party ran — last, as it came first. The saga keeps the compensating mode from here on.
    /// </summary>
    private static async Task StartCompensation(BehaviorContext<SeparationSagaState> ctx)
    {
        var completed = Split(ctx.Saga.CompletedParties);
        var parties = Split(ctx.Saga.PendingParties).Concat(completed).ToList();
        completed.Reverse();
        // PLAN-63 (review): Auth.Directory is compensated whenever it is a party of this saga — completed, faulted, timed out with others
        // (LastFaultParty then holds a list) or still retrying: its execution may have taken roles before it acknowledged, and its
        // compensation gives back only its own snapshot (nothing when it took nothing).
        if ((parties.Contains(ProcessParties.AuthDirectory, StringComparer.OrdinalIgnoreCase)
             || Split(ctx.Saga.LastFaultParty ?? "").Contains(ProcessParties.AuthDirectory, StringComparer.OrdinalIgnoreCase))
            && !completed.Contains(ProcessParties.AuthDirectory, StringComparer.OrdinalIgnoreCase))
            completed.Insert(0, ProcessParties.AuthDirectory);
        if (parties.Contains(ProcessParties.Contracts, StringComparer.OrdinalIgnoreCase)
            && !completed.Contains(ProcessParties.Contracts, StringComparer.OrdinalIgnoreCase))
            completed.Add(ProcessParties.Contracts);

        ctx.Saga.IsCompensating = true;
        ctx.Saga.PendingParties = string.Join(',', completed);
        ctx.Saga.CompletedParties = "";
        ctx.Saga.UpdatedAt = DateTime.UtcNow;
        foreach (var party in completed)
            await PublishPartyCommand(ctx, party, compensate: true);
    }
}

public record SeparationPartyTimeoutMsg
{
    public Guid SeparationRecordId { get; init; }
    public string Party { get; init; } = "*";
}

public interface ISeparationSagaFinalized
{
    Guid SeparationRecordId { get; }
    bool Success { get; }

    /// <summary>PLAN-63 (§2): the compensation ended — the record and its transaction become <c>Cancelled</c>.</summary>
    bool Cancelled => false;
}
