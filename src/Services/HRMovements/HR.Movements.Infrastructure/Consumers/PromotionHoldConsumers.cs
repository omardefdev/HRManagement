using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Movements.Infrastructure.Consumers;

/// <summary>
/// PLAN-74 (P-6): HR.Core held a position for an approved promotion — stored on the request through the guard (the employee's lock).
/// A request no longer waiting for it (rejected, cancelled, or returned to pending) does not keep it: the hold is released, in the same
/// transaction.
/// </summary>
public sealed class PromotionPositionHeldConsumer(MovementsDbContext db, MovementConflictGuard guard, ILogger<PromotionPositionHeldConsumer> logger)
    : IConsumer<IPromotionPositionHeld>
{
    public async Task Consume(ConsumeContext<IPromotionPositionHeld> context)
    {
        var m = context.Message;
        var known = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, context.CancellationToken);
        if (known is null)
            return;

        PromotionRequest? current = null;
        var keep = false;
        await guard.ExecuteAtomicAsync(
            new MovementDecision(MovementKind.Promotion, known.Id, known.TenantId, known.EmployeeId, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, ct);
                keep = current is { IsCancelled: false, Status: PromotionRequestStatus.Approved, HoldState: PromotionHoldState.Requested or PromotionHoldState.Held };
                return keep ? MovementPreparation.ProceedClosing() : MovementPreparation.Stop("الطلب لا ينتظر حجز منصب");
            },
            ct =>
            {
                current!.HoldState = PromotionHoldState.Held;
                current.HeldPositionId = m.FundedPositionId;
                current.HeldPositionCode = m.PositionCode.Length > PromotionRequest.GradeCodeMaxLength ? m.PositionCode[..PromotionRequest.GradeCodeMaxLength] : m.PositionCode;
                current.HoldRefusal = null;
                current.HoldUpdatedAt = DateTime.UtcNow;
                return Task.FromResult<string?>(null);
            },
            context.CancellationToken);

        if (keep)
        {
            logger.LogInformation("Promotion {PromotionRequestId}: hold of position {PositionId} confirmed.", m.PromotionRequestId, m.FundedPositionId);
            return;
        }

        // Nothing waits for this position: it is released, so it is free again (idempotent in HR.Core).
        await context.Publish<IReleasePromotionPosition>(new
        {
            m.PromotionRequestId,
            m.EmployeeId,
            Reason = "الطلب لا ينتظر حجز منصب",
            m.CorrelationId,
            m.TenantId,
        });
    }
}

/// <summary>
/// PLAN-74 (P-6): HR.Core held nothing (no free position is left in the target grade) — the approval returns to «قيد الانتظار» through the
/// guard, with HR.Core's reason on the page; the approval's step is undone, so a later approval decides again.
/// </summary>
public sealed class PromotionPositionHoldRefusedConsumer(MovementsDbContext db, MovementConflictGuard guard, ILogger<PromotionPositionHoldRefusedConsumer> logger)
    : IConsumer<IPromotionPositionHoldRefused>
{
    public async Task Consume(ConsumeContext<IPromotionPositionHoldRefused> context)
    {
        var m = context.Message;
        var known = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, context.CancellationToken);
        if (known is null)
            return;

        PromotionRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            new MovementDecision(MovementKind.Promotion, known.Id, known.TenantId, known.EmployeeId, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, ct);
                return current is { IsCancelled: false, Status: PromotionRequestStatus.Approved, HoldState: PromotionHoldState.Requested }
                    ? MovementPreparation.ProceedClosing()
                    : MovementPreparation.Stop("الطلب لا ينتظر حجز منصب");
            },
            async ct =>
            {
                current!.Status = PromotionRequestStatus.Pending;
                current.HoldState = PromotionHoldState.Refused;
                current.HoldRefusal = m.Reason.Length > PromotionRequest.ReasonMaxLength ? m.Reason[..PromotionRequest.ReasonMaxLength] : m.Reason;
                current.HoldUpdatedAt = DateTime.UtcNow;
                // The stored estimate belonged to the approval that is undone.
                PromotionPayEstimate.Clear(current);
                var approved = await db.MovementChecklists.FirstOrDefaultAsync(
                    c => c.CorrelationId == current.Id && c.MovementKind == MovementKind.Promotion && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null)
                    MovementWorkflowRules.ClearStep(approved);
                return null;
            },
            context.CancellationToken);

        if (outcome.Applied)
            logger.LogInformation("Promotion {PromotionRequestId}: no position held; returned to pending.", m.PromotionRequestId);
    }
}
