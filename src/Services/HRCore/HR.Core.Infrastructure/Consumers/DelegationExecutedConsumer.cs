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
        var existing = await db.DelegationRecords.FirstOrDefaultAsync(r => r.DelegationRequestId == m.DelegationRequestId, context.CancellationToken);
        if (existing is not null)
        {
            // Review L3: the end arrived first and left a closed record without its details — they are filled in, the record stays closed.
            if (existing.State != DelegationRecordState.Active && existing.HostOrg.Length == 0)
            {
                existing.HostOrg = m.HostOrg.Length > DelegationRecord.HostOrgMaxLength ? m.HostOrg[..DelegationRecord.HostOrgMaxLength] : m.HostOrg;
                existing.StartDate = DateOnly.FromDateTime(m.StartDate);
                existing.EndDate = DateOnly.FromDateTime(m.EndDate);
                await db.SaveChangesAsync(context.CancellationToken);
            }

            return;
        }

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

/// <summary>
/// PLAN-74 (P-9): the end of a delegation closes its record — ended (closed) or cancelled. An end that arrives before the record (a retry
/// or a redelivery of the start) leaves the record closed (review L3), so the start, when it comes, does not open it again.
/// </summary>
public sealed class DelegationEndedConsumer(HRCoreDbContext db, ILogger<DelegationEndedConsumer> logger) : IConsumer<IDelegationEnded>
{
    public async Task Consume(ConsumeContext<IDelegationEnded> context)
    {
        var m = context.Message;
        var record = await db.DelegationRecords.FirstOrDefaultAsync(r => r.DelegationRequestId == m.DelegationRequestId, context.CancellationToken);
        var state = string.Equals(m.Outcome, "Cancelled", StringComparison.Ordinal) ? DelegationRecordState.Cancelled : DelegationRecordState.Ended;
        if (record is null)
        {
            var day = DateOnly.FromDateTime(m.EndedAt);
            record = new DelegationRecord
            {
                EmployeeId = m.EmployeeId,
                DelegationRequestId = m.DelegationRequestId,
                StartDate = day,
                EndDate = day,
                State = state,
                EndedAt = m.EndedAt,
            };
            db.DelegationRecords.Add(record);
        }
        else if (record.State == DelegationRecordState.Active)
        {
            record.State = state;
            record.EndedAt = m.EndedAt;
        }
        else
        {
            return;
        }

        try
        {
            await db.SaveChangesAsync(context.CancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            throw new DbUpdateConcurrencyException("PLAN-74: the delegation's record was written concurrently; retried.", ex);
        }
        logger.LogInformation("HR.Core: delegation {DelegationRequestId} closed as {State}.", m.DelegationRequestId, record.State);
    }
}
