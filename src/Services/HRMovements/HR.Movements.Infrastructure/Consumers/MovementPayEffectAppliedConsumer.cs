using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Movements.Infrastructure.Consumers;

/// <summary>
/// PLAN-73 (P-9): the transfer's financial impact as a <b>read model</b> of what Payroll applied (<c>IMovementPayEffectApplied</c>): one
/// row per transfer request among Payroll's rows (a filtered unique index), updated in place — a redelivery writes the same values, and an
/// older message never overwrites a newer one (a compensation after its application). Nobody types this row; the rows entered by hand
/// before this plan stay as they were. A secondment's «no change» has no transfer row.
/// </summary>
public sealed class MovementPayEffectAppliedConsumer(MovementsDbContext db, ILogger<MovementPayEffectAppliedConsumer> logger)
    : IConsumer<IMovementPayEffectApplied>
{
    public async Task Consume(ConsumeContext<IMovementPayEffectApplied> context)
    {
        var m = context.Message;
        if (!string.Equals(m.MovementType, "Transfer", StringComparison.Ordinal))
            return;

        var ct = context.CancellationToken;
        var transfer = await db.TransferRequests.AsNoTracking()
            .Where(t => t.Id == m.MovementRequestId)
            .Select(t => new { t.Id, t.EmployeeId })
            .FirstOrDefaultAsync(ct);
        if (transfer is null)
        {
            logger.LogWarning("Payroll's pay effect names transfer request {TransferRequestId}, unknown here; no read-model row.", m.MovementRequestId);
            return;
        }

        var row = await db.TransferFinancialImpacts.FirstOrDefaultAsync(
            i => i.TransferRequestId == m.MovementRequestId && i.Origin == TransferFinancialImpactOrigin.AppliedByPayroll, ct);
        if (row is not null && row.CalculatedAt > m.OccurredAt)
            return;
        if (row is null)
        {
            row = new TransferFinancialImpact
            {
                TransferRequestId = transfer.Id,
                EmployeeId = transfer.EmployeeId,
                Origin = TransferFinancialImpactOrigin.AppliedByPayroll,
            };
            db.TransferFinancialImpacts.Add(row);
        }

        row.PayrollOutcome = m.Outcome;
        row.ChangeRequestId = m.ChangeRequestId;
        row.AppliedFrom = m.AppliedFrom;
        row.PreviousGradeCode = m.PayGradeCodeBefore;
        row.NewGradeCode = m.PayGradeCodeAfter;
        row.PreviousBaseSalary = m.BaseSalaryBefore;
        row.NewBaseSalary = m.BaseSalaryAfter;
        row.SalaryChange = (m.BaseSalaryAfter ?? 0m) - (m.BaseSalaryBefore ?? 0m);
        row.AllowanceChange = 0m;
        row.PendingRetroAmount = m.PendingRetroAmount;
        row.PendingFrom = m.PendingFrom;
        row.PendingTo = m.PendingTo;
        row.NoChangeReason = m.NoChangeReason;
        row.CalculatedAt = m.OccurredAt;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            // The same effect consumed twice at once: the bus retries a concurrency failure, and the retry updates the winner's row.
            throw new DbUpdateConcurrencyException($"Transfer {m.MovementRequestId}: the read-model row was written concurrently; retried.", ex);
        }
    }
}
