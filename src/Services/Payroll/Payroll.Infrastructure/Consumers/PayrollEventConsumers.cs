using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payroll.Application.Features.InboundEvents;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Enums;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Data;

namespace Payroll.Infrastructure.Consumers;

// INT-002: inbox dedupe is handled by InboxConsumeFilter (same TX as business SaveChanges).

public class ContractActivatedConsumer(IMediator mediator) : IConsumer<IContractActivated>
{
    public async Task Consume(ConsumeContext<IContractActivated> context)
    {
        var m = context.Message;
        await mediator.Send(new HandleContractActivatedCommand(
            m.ContractId, m.EmployeeId, m.ContractType, m.StartDate, m.BaseSalary, m.PayGradeCode),
            context.CancellationToken);
    }
}

public class SeparationCompletedConsumer : IConsumer<ISeparationCompleted>
{
    public Task Consume(ConsumeContext<ISeparationCompleted> context)
    {
        // Settlement creation runs only via IExecuteSeparationParty to avoid duplicate EOS rows.
        return Task.CompletedTask;
    }
}

/// <summary>INT-003 / FUN-002: Payroll party for separation saga.</summary>
public class SeparationPartyConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<IExecuteSeparationParty>
{
    public async Task Consume(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
            return;

        await PartyAckFlow.RunAsync(context, async () =>
        {
            string evidence;
            if (m.Compensate)
            {
                // PLAN-63 (§2, P-7): by the separation's markers only; an approved settlement or an applied deduction faults.
                evidence = await mediator.Send(new CompensateSeparationCommand(m.EmployeeId, m.SeparationRecordId), context.CancellationToken);
            }
            else
            {
                // PLAN-64 (§1): the execution's service snapshot (v4); a message without it faults in the handler.
                await mediator.Send(new HandleSeparationCompletedCommand(
                    m.EmployeeId,
                    m.SeparationType,
                    m.EffectiveDate,
                    m.SeparationRecordId,
                    m.SourceLegalRegimeId,
                    m.PayrollRegimeCode,
                    m.ServiceStartDate,
                    m.ServiceInterruptionDays,
                    m.LeaveDaysBalance,
                    m.LeaveBalanceBasis),
                    context.CancellationToken);
                // PLAN-64 (§1): the evidence is the settlement, always — never «payroll:settled» without one.
                var eosId = await db.EndOfServiceSettlements.AsNoTracking()
                    .Where(e => e.SeparationRecordId == m.SeparationRecordId)
                    .OrderByDescending(e => e.CreatedAt)
                    .Select(e => (Guid?)e.Id)
                    .FirstOrDefaultAsync(context.CancellationToken)
                    ?? throw new EndOfServiceCalculationException("لم تُنشأ تسوية نهاية الخدمة للفصل");
                evidence = $"eos:{eosId}";
            }

            // PLAN-63 (§2): the acknowledgement says which command it answers.
            await context.Publish<ISeparationPartyCompleted>(new
            {
                m.SeparationRecordId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = evidence,
                m.CorrelationId,
                m.TenantId,
                Compensated = m.Compensate
            });
        }, ex => context.Publish<ISeparationPartyFaulted>(new
        {
            m.SeparationRecordId,
            m.EmployeeId,
            m.Party,
            Reason = ex.Message,
            m.CorrelationId,
            m.TenantId,
            Compensated = m.Compensate
        }));
    }
}

/// <summary>
/// INT-003, PLAN-73 (P-4): Payroll's party in the transfer saga — <b>the one point of application</b> of a transfer's pay effect. The
/// work is <see cref="MovementPayEffectService"/>: one row per request under a unique index, one system change of the salary-change
/// applier, no one-off payment. The acknowledgement names the change request (<c>payroll:transfer:{id}</c>) or says there was none; a
/// refusal faults the party with its reason. A redelivery or a resume finds the row and acknowledges the same evidence again.
/// </summary>
public class TransferPartyConsumer(MovementPayEffectService service, ILogger<TransferPartyConsumer> logger) : IConsumer<IExecuteTransferParty>
{
    public async Task Consume(ConsumeContext<IExecuteTransferParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
            return;

        await PartyAckFlow.RunAsync(context, async () =>
        {
            MovementPayEffectResult result;
            if (m.Compensate)
            {
                result = await service.CompensateTransferAsync(m.TransferRequestId, m.EmployeeId, m.ExecutedAt, context.CancellationToken);
            }
            else
            {
                var earlier = m.EffectiveDate is null;
                if (earlier)
                    MovementLegacyMessages.Count(logger, "transfer", m.TransferRequestId, m.SalaryChange, m.AllowanceChange);
                var approved = m.ApprovedBaseSalary is null && m.ApprovedPayGradeCode is null && m.ApprovedPayStartsFrom is null
                    ? null
                    : new ApprovedPayEstimate(m.ApprovedPayGradeCode, m.ApprovedBaseSalary, m.ApprovedPayStartsFrom);
                result = await service.ApplyTransferAsync(
                    new TransferPayEffectCommand(
                        m.TransferRequestId,
                        m.EmployeeId,
                        m.FromOrgUnitId,
                        m.ToOrgUnitId,
                        // An earlier version carries no decision date: its execution's day (and its amounts are not read).
                        m.EffectiveDate ?? DateOnly.FromDateTime(m.ExecutedAt),
                        m.TargetPayGradeCode,
                        m.PayrollRegimeCode,
                        m.ExecutedAt,
                        earlier,
                        approved),
                    context.CancellationToken);
            }

            await context.Publish<ITransferPartyCompleted>(new
            {
                m.TransferRequestId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = result.Evidence,
                m.CorrelationId,
                m.TenantId
            });
        }, ex => context.Publish<ITransferPartyFaulted>(new
        {
            m.TransferRequestId,
            m.EmployeeId,
            m.Party,
            Reason = ex.Message,
            m.CorrelationId,
            m.TenantId
        }));
    }
}

/// <summary>INT-003: Payroll party for hire saga (profile already created via contract activate).</summary>
public class HirePartyConsumer : IConsumer<IExecuteHireParty>
{
    public async Task Consume(ConsumeContext<IExecuteHireParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
            return;

        await context.Publish<IHirePartyCompleted>(new
        {
            m.ServiceTransactionId,
            m.EmployeeId,
            m.Party,
            EvidenceRef = m.Compensate ? "payroll:hire-compensate" : "payroll:hire-ack",
            m.CorrelationId,
            m.TenantId
        });
    }
}

/// <summary>
/// INT-003, PLAN-73 (D-MOV-6): Payroll's party in the secondment saga. A secondment has no pay effect until it is decided in law: the
/// request's row records «no change» with its reason, whatever <c>SecondmentAllowancePercent</c> holds, and nothing is paid.
/// </summary>
public class SecondmentPartyConsumer(MovementPayEffectService service, ILogger<SecondmentPartyConsumer> logger) : IConsumer<IExecuteSecondmentParty>
{
    public async Task Consume(ConsumeContext<IExecuteSecondmentParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
            return;

        await PartyAckFlow.RunAsync(context, async () =>
        {
            MovementPayEffectResult result;
            if (m.Compensate)
            {
                result = await service.CompensateSecondmentAsync(m.SecondmentRequestId, m.EmployeeId, m.ActivatedAt, context.CancellationToken);
            }
            else
            {
                if (m.StartDate is null)
                    MovementLegacyMessages.Count(logger, "secondment", m.SecondmentRequestId, null, null);
                result = await service.ApplySecondmentAsync(
                    m.SecondmentRequestId,
                    m.EmployeeId,
                    m.StartDate ?? DateOnly.FromDateTime(m.ActivatedAt),
                    m.ActivatedAt,
                    m.StartDate is null,
                    context.CancellationToken);
            }

            await context.Publish<ISecondmentPartyCompleted>(new
            {
                m.SecondmentRequestId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = result.Evidence,
                m.CorrelationId,
                m.TenantId
            });
        }, ex => context.Publish<ISecondmentPartyFaulted>(new
        {
            m.SecondmentRequestId,
            m.EmployeeId,
            m.Party,
            Reason = ex.Message,
            m.CorrelationId,
            m.TenantId
        }));
    }
}

/// <summary>
/// PLAN-73 (P-4): Payroll's consumer of the transfer's final event. It <b>applies nothing</b> — the party step did, once. It checks that the
/// request has its effect row; a request without one (or an event without a request id) is counted
/// (<c>movement_pay_effect_missing_total{kind="transfer"}</c>) and named in a warning.
/// </summary>
public class TransferExecutedConsumer(MovementPayEffectService service, ILogger<TransferExecutedConsumer> logger) : IConsumer<ITransferExecuted>
{
    public async Task Consume(ConsumeContext<ITransferExecuted> context)
    {
        var m = context.Message;
        if (m.EffectiveDate is null)
            MovementPayEffectMetrics.CountLegacy("transfer", "final-earlier-version");
        if (m.TransferRequestId is not Guid request
            || !await service.HasEffectAsync(MovementPayEffectKind.Transfer, request, context.CancellationToken))
        {
            MovementPayEffectMetrics.CountMissing("transfer");
            logger.LogWarning(
                "Transfer executed for employee {EmployeeId} (request {TransferRequestId}) has no pay effect row in Payroll; nothing is applied from the final event.",
                m.EmployeeId, m.TransferRequestId);
        }
    }
}

public class LeaveApprovedConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<ILeaveApproved>
{
    public async Task Consume(ConsumeContext<ILeaveApproved> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(LeaveApprovedConsumer), context.CancellationToken))
            return;

        var m = context.Message;
        await mediator.Send(new HandleLeaveApprovedCommand(
            m.LeaveRequestId, m.EmployeeId, m.LeaveType, m.DurationDays,
            DateOnly.FromDateTime(m.StartDate), DateOnly.FromDateTime(m.EndDate)),
            context.CancellationToken);

        await db.TryRecordAsync(context, nameof(LeaveApprovedConsumer), context.CancellationToken);
    }
}

public class LeaveCancelledConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<ILeaveCancelled>
{
    public async Task Consume(ConsumeContext<ILeaveCancelled> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(LeaveCancelledConsumer), context.CancellationToken))
            return;

        var m = context.Message;
        await mediator.Send(new HandleLeaveCancelledCommand(
            m.LeaveRequestId, m.EmployeeId, m.LeaveType, m.DurationDays,
            DateOnly.FromDateTime(m.StartDate), DateOnly.FromDateTime(m.EndDate)),
            context.CancellationToken);

        await db.TryRecordAsync(context, nameof(LeaveCancelledConsumer), context.CancellationToken);
    }
}

public class AdvanceApprovedConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<IAdvanceApproved>
{
    public async Task Consume(ConsumeContext<IAdvanceApproved> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(AdvanceApprovedConsumer), context.CancellationToken))
            return;

        var m = context.Message;
        await mediator.Send(new HandleAdvanceApprovedCommand(
            m.AdvanceRequestId, m.EmployeeId, m.Amount, m.MonthlyInstallment, m.NumberOfInstallments),
            context.CancellationToken);

        await db.TryRecordAsync(context, nameof(AdvanceApprovedConsumer), context.CancellationToken);
    }
}

public class EmployeeCreatedConsumer(IMediator mediator) : IConsumer<IEmployeeCreated>
{
    public async Task Consume(ConsumeContext<IEmployeeCreated> context) =>
        await mediator.Send(new HandleEmployeeCreatedCommand(
            context.Message.EmployeeId,
            context.Message.PrimaryOrgUnitId,
            context.Message.PayrollRegimeCode), context.CancellationToken);
}

/// <summary>PLAN-82 (P-10): the service regime two people decided reaches the employee's pay profile.</summary>
public class EmployeeServiceRegimeSetConsumer(IMediator mediator) : IConsumer<IEmployeeServiceRegimeSet>
{
    public async Task Consume(ConsumeContext<IEmployeeServiceRegimeSet> context) =>
        await mediator.Send(new HandleEmployeeServiceRegimeSetCommand(
            context.Message.EmployeeId, context.Message.PayrollRegimeCode, context.Message.EffectiveFrom, context.Message.DecisionReference),
            context.CancellationToken);
}

/// <summary>
/// PLAN-73 (P-4): Payroll's consumer of the secondment's final event. It applies nothing; a request without its effect row is counted
/// (<c>movement_pay_effect_missing_total{kind="secondment"}</c>) and named in a warning.
/// </summary>
public class SecondmentExecutedConsumer(MovementPayEffectService service, ILogger<SecondmentExecutedConsumer> logger) : IConsumer<ISecondmentExecuted>
{
    public async Task Consume(ConsumeContext<ISecondmentExecuted> context)
    {
        var m = context.Message;
        if (!await service.HasEffectAsync(MovementPayEffectKind.Secondment, m.SecondmentRequestId, context.CancellationToken))
        {
            MovementPayEffectMetrics.CountMissing("secondment");
            logger.LogWarning(
                "Secondment executed for employee {EmployeeId} (request {SecondmentRequestId}) has no pay effect row in Payroll; nothing is applied from the final event.",
                m.EmployeeId, m.SecondmentRequestId);
        }
    }
}

/// <summary>
/// PLAN-73 (P-5): a party command of an earlier version carries no decision date. Its date is the execution's day, its amounts are not
/// read, and it is counted (<c>movement_legacy_message_total{kind,reason}</c>); a non-zero amount is logged by the request's id only (never
/// the amount), so a person can make a manual salary-change request if one is needed.
/// </summary>
internal static class MovementLegacyMessages
{
    public static void Count(ILogger logger, string kind, Guid requestId, decimal? salaryChange, decimal? allowanceChange)
    {
        var carriedAmount = salaryChange is not (null or 0m) || allowanceChange is not (null or 0m);
        MovementPayEffectMetrics.CountLegacy(kind, carriedAmount ? "amount-ignored" : "no-effective-date");
        if (carriedAmount)
        {
            logger.LogWarning(
                "Movement request {RequestId} ({Kind}) arrived in an earlier message version with an amount; the amount is ignored — a manual salary-change request decides any difference.",
                requestId, kind);
        }
    }
}

/// <summary>
/// PLAN-80 (P-7): a mission's message with its inbox — a message recorded is skipped, and a message is recorded when its work is done,
/// also when that work is nothing (the allowance's switch off, no decision, no amount).
/// </summary>
public class MissionApprovedConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<IMissionApproved>
{
    public async Task Consume(ConsumeContext<IMissionApproved> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(MissionApprovedConsumer), context.CancellationToken))
            return;

        var m = context.Message;
        await mediator.Send(new HandleMissionApprovedCommand(m.MissionFileId, m.EmployeeId, m.Destination, m.DecisionNumber, m.DecisionDate),
            context.CancellationToken);

        await db.TryRecordAsync(context, nameof(MissionApprovedConsumer), context.CancellationToken);
    }
}

public class DisciplinaryActionTakenConsumer(IMediator mediator, PayrollDbContext db) : IConsumer<IDisciplinaryActionTaken>
{
    public async Task Consume(ConsumeContext<IDisciplinaryActionTaken> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(DisciplinaryActionTakenConsumer), context.CancellationToken))
            return;

        var m = context.Message;
        // PLAN-76 (P-7): a typed message (its Effect present) also schedules its installments and unpaid days, once per decision.
        await mediator.Send(new HandleDisciplinaryActionCommand(
            m.ActionId, m.EmployeeId, m.ActionType, m.PenaltyDays, m.Notes, m.Effect, m.EffectFrom, m.TenantId),
            context.CancellationToken);

        await db.TryRecordAsync(context, nameof(DisciplinaryActionTakenConsumer), context.CancellationToken);
    }
}

/// <summary>
/// PLAN-76 (P-10, D-76-4): an appeal that modified or revoked a decision whose typed effect Payroll already scheduled. The rows no run applied
/// are brought to the standing effect (removed, rewritten from the first open month), and what a run applied beyond it returns by one positive
/// adjustment the first regular run takes — once per appeal: the schedule keeps the appeal, and the inbox drops a second copy. A decision from
/// before PLAN-76 (no snapshot) and an upheld appeal change nothing here. Before the effect's message the schedule is missing: the handler
/// throws, and the bus delivers this message again.
/// </summary>
public class DisciplinaryAppealDecidedConsumer(
    PayrollDbContext db,
    Payroll.Application.Services.DisciplinaryEffectScheduler scheduler,
    Payroll.Application.Abstractions.IPayrollRepository repository)
    : IConsumer<IDisciplinaryAppealDecided>
{
    public async Task Consume(ConsumeContext<IDisciplinaryAppealDecided> context)
    {
        var m = context.Message;
        if (!m.EffectPublished || !m.EffectHadSnapshot
            || !(string.Equals(m.Outcome, "Modified", StringComparison.Ordinal) || string.Equals(m.Outcome, "Revoked", StringComparison.Ordinal)))
            return;
        if (await db.ShouldSkipAsync(context, nameof(DisciplinaryAppealDecidedConsumer), context.CancellationToken))
            return;

        var standing = string.Equals(m.Outcome, "Revoked", StringComparison.Ordinal) ? null : m.StandingEffect;
        // The employee's disciplinary rows one decision at a time (the cap's room, another suspension's days), to the commit.
        await using var opened = await repository.LockEmployeeDisciplineAsync(m.EmployeeId, context.CancellationToken);
        await scheduler.ReviseAsync(m.ActionId, m.AppealId, standing, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
        if (opened is not null)
            await opened.CommitAsync(context.CancellationToken);
        await db.TryRecordAsync(context, nameof(DisciplinaryAppealDecidedConsumer), context.CancellationToken);
    }
}

public class TrainingCompletedConsumer(IMediator mediator) : IConsumer<ITrainingCompleted>
{
    public async Task Consume(ConsumeContext<ITrainingCompleted> context)
    {
        var m = context.Message;
        await mediator.Send(new HandleTrainingCompletedCommand(m.EmployeeId, m.CourseId, m.Score),
            context.CancellationToken);
    }
}

/// <summary>
/// PLAN-57 (§4, §5): payroll's consumer of the attendance handover (it replaces <c>AttendancePeriodClosedConsumer</c>, which took
/// the first close only, ignored a zero absence and any later version, and had no inbox). Idempotent in two layers: the inbox
/// receipt, staged in the transaction that writes the rows, and the unique <c>SourceReference</c> of each version's difference row.
/// </summary>
public class AttendanceSummaryPublishedConsumer(PayrollDbContext db) : IConsumer<IAttendanceSummaryPublished>
{
    public async Task Consume(ConsumeContext<IAttendanceSummaryPublished> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(AttendanceSummaryPublishedConsumer), context.CancellationToken))
            return;

        var messageId = context.MessageId?.ToString();
        await new AttendanceSummaryHandoff(db).ApplyAsync(
            context.Message,
            () =>
            {
                if (string.IsNullOrEmpty(messageId))
                    return;
                Guid tenantId;
                try
                {
                    tenantId = IntegrationMessageInboxExtensions.ResolveInboxTenantId();
                }
                catch (InvalidOperationException)
                {
                    tenantId = context.Message.TenantId ?? Guid.Empty;
                }

                db.StageReceipt(messageId, nameof(AttendanceSummaryPublishedConsumer), tenantId);
            },
            context.CancellationToken);
    }
}

/// <summary>
/// PLAN-74 (P-7, P-8): Payroll's party in the promotion saga — <b>the only caller</b> of the service for a promotion. The forward step
/// applies the grade and the base through PLAN-73's service (one row per execution attempt, one change through the applier, source «ترفيع»,
/// the request as its reference); the compensation undoes it by PLAN-73's four cases. The acknowledgement names the change request
/// (<c>payroll:promotion:{id}</c>) and its mode; a refusal faults the party with its reason, nothing applied.
/// </summary>
public class PromotionPartyConsumer(MovementPayEffectService service) : IConsumer<IExecutePromotionParty>
{
    public async Task Consume(ConsumeContext<IExecutePromotionParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
            return;

        await PartyAckFlow.RunAsync(context, async () =>
        {
            var result = m.Compensate
                ? await service.CompensatePromotionAsync(m.ExecutionId, m.EmployeeId, m.ExecutedAt, context.CancellationToken)
                : await service.ApplyPromotionAsync(
                    new PromotionPayEffectCommand(
                        m.PromotionRequestId,
                        m.ExecutionId,
                        m.EmployeeId,
                        m.EffectiveDate,
                        m.FromGradeCode,
                        m.ToGradeCode,
                        m.ExecutedAt,
                        m.ApprovedBaseSalary is null && m.ApprovedPayGradeCode is null && m.ApprovedPayStartsFrom is null
                            ? null
                            : new ApprovedPayEstimate(m.ApprovedPayGradeCode, m.ApprovedBaseSalary, m.ApprovedPayStartsFrom)),
                    context.CancellationToken);

            await context.Publish<IPromotionPartyCompleted>(new
            {
                m.PromotionRequestId,
                m.ExecutionId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = result.Evidence,
                Compensated = m.Compensate,
                m.CorrelationId,
                m.TenantId
            });
        }, ex => context.Publish<IPromotionPartyFaulted>(new
        {
            m.PromotionRequestId,
            m.ExecutionId,
            m.EmployeeId,
            m.Party,
            Reason = ex.Message,
            Compensated = m.Compensate,
            m.CorrelationId,
            m.TenantId
        }));
    }
}

/// <summary>
/// PLAN-74 (P-8): the promotion's final event informs and applies nothing — Payroll checks that the attempt has its row and counts
/// <c>movement_pay_effect_missing{kind="promotion"}</c> when it has none; a version 1 message (no grade code) is counted as legacy.
/// </summary>
public class PromotionExecutedConsumer(MovementPayEffectService service, ILogger<PromotionExecutedConsumer> logger) : IConsumer<IPromotionExecuted>
{
    public async Task Consume(ConsumeContext<IPromotionExecuted> context)
    {
        var m = context.Message;
        if (m.FromGradeCode is null)
        {
            MovementPayEffectMetrics.CountLegacy("promotion", "final-earlier-version");
            return;
        }

        if (!await service.HasEffectAsync(MovementPayEffectKind.Promotion, m.ExecutionId ?? m.PromotionRequestId, context.CancellationToken))
        {
            MovementPayEffectMetrics.CountMissing("promotion");
            logger.LogWarning(
                "Promotion executed for employee {EmployeeId} (request {PromotionRequestId}) has no pay effect row in Payroll; nothing is applied from the final event.",
                m.EmployeeId, m.PromotionRequestId);
        }
    }
}
