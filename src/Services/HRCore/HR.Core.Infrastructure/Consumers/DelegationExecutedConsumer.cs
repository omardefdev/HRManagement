using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// PLAN-74 (P-9): an executed delegation («ندب») becomes HR.Core's delegation record (active) — no line of notes; one row per request
/// under a unique index, so a redelivery finds it. It changes no regime and no pay (D-MOV-6).
/// </summary>
public sealed class DelegationExecutedConsumer(HRCoreDbContext db, ILogger<DelegationExecutedConsumer> logger) : IConsumer<IDelegationExecuted>
{
    public async Task Consume(ConsumeContext<IDelegationExecuted> context)
    {
        var m = context.Message;
        if (await db.DelegationRecords.AnyAsync(r => r.DelegationRequestId == m.DelegationRequestId, context.CancellationToken))
            return;

        db.DelegationRecords.Add(new DelegationRecord
        {
            EmployeeId = m.EmployeeId,
            DelegationRequestId = m.DelegationRequestId,
            HostOrg = m.HostOrg.Length > DelegationRecord.HostOrgMaxLength ? m.HostOrg[..DelegationRecord.HostOrgMaxLength] : m.HostOrg,
            StartDate = DateOnly.FromDateTime(m.StartDate),
            EndDate = DateOnly.FromDateTime(m.EndDate),
            State = DelegationRecordState.Active,
        });
        try
        {
            await db.SaveChangesAsync(context.CancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            throw new DbUpdateConcurrencyException("PLAN-74: the delegation's record was written concurrently; retried.", ex);
        }

        logger.LogInformation("HR.Core: delegation {DelegationRequestId} of employee {EmployeeId} recorded.", m.DelegationRequestId, m.EmployeeId);
    }
}

/// <summary>PLAN-74 (P-9): the end of a delegation closes its record — ended (closed) or cancelled. Nothing to close: nothing done.</summary>
public sealed class DelegationEndedConsumer(HRCoreDbContext db, ILogger<DelegationEndedConsumer> logger) : IConsumer<IDelegationEnded>
{
    public async Task Consume(ConsumeContext<IDelegationEnded> context)
    {
        var m = context.Message;
        var record = await db.DelegationRecords.FirstOrDefaultAsync(r => r.DelegationRequestId == m.DelegationRequestId, context.CancellationToken);
        if (record is null || record.State != DelegationRecordState.Active)
            return;
        record.State = string.Equals(m.Outcome, "Cancelled", StringComparison.Ordinal) ? DelegationRecordState.Cancelled : DelegationRecordState.Ended;
        record.EndedAt = m.EndedAt;
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogInformation("HR.Core: delegation {DelegationRequestId} closed as {State}.", m.DelegationRequestId, record.State);
    }
}
