using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Movements.Infrastructure.Consumers;

/// <summary>
/// PLAN-74 (P-7): the promotion saga's end — Payroll applied the grade and the base — marks the request «منفَّذ» through the guard (the
/// employee's lock, no conflict check: the decision to execute was checked when it was taken), writes the execution record, completes the
/// checklist's step and turns the hold into the occupancy, as <c>TransferExecutedConsumer</c> does for a transfer. Only the request's own
/// running attempt counts; a replay of a request already executed changes nothing.
/// </summary>
public sealed class PromotionExecutedConsumer(MovementsDbContext db, MovementConflictGuard guard, ILogger<PromotionExecutedConsumer> logger)
    : IConsumer<IPromotionExecuted>
{
    public async Task Consume(ConsumeContext<IPromotionExecuted> context)
    {
        var m = context.Message;
        if (m.FromGradeCode is null || m.ExecutionId is not Guid execution)
            return;
        var known = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, context.CancellationToken);
        if (known is null || known.IsCancelled || known.Status != PromotionRequestStatus.Approved)
            return;

        PromotionRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            new MovementDecision(MovementKind.Promotion, known.Id, known.TenantId, known.EmployeeId, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(p => p.Id == m.PromotionRequestId, ct);
                return current is { IsCancelled: false, Status: PromotionRequestStatus.Approved } && current.ExecutionId == execution
                    ? MovementPreparation.ProceedClosing()
                    : MovementPreparation.Stop("الطلب لا ينتظر نهاية هذا التنفيذ");
            },
            async ct =>
            {
                current!.Status = PromotionRequestStatus.Executed;
                if (current.HoldState == PromotionHoldState.Held)
                    current.HoldState = PromotionHoldState.Occupied;
                if (!await db.MovementExecutionRecords.AnyAsync(r => r.PromotionRequestId == current.Id, ct))
                {
                    db.MovementExecutionRecords.Add(new MovementExecutionRecord
                    {
                        PromotionRequestId = current.Id,
                        EmployeeId = current.EmployeeId,
                        ExecutedAt = DateTime.UtcNow,
                        Notes = $"ترفيع {current.FromGradeCode} -> {current.ToGradeCode}",
                    });
                }

                var executed = await db.MovementChecklists.FirstOrDefaultAsync(
                    c => c.CorrelationId == current.Id && c.MovementKind == MovementKind.Promotion && c.Step == MovementChecklistStep.Executed, ct);
                if (executed is not null && !executed.IsCompleted)
                    MovementWorkflowRules.MarkStep(executed, null, $"promotion-saga:{execution:N}:executed");
                return null;
            },
            context.CancellationToken);

        if (outcome.Applied)
            logger.LogInformation("Promotion {PromotionRequestId} marked executed after its saga {ExecutionId} finished.", m.PromotionRequestId, execution);
    }
}
