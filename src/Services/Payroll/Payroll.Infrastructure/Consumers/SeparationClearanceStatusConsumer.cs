using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payroll.Domain.Entities;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace Payroll.Infrastructure.Consumers;

/// <summary>
/// PLAN-64 (§4, P-8, D-SEP-5): the first consumer of PLAN-62's <see cref="ISeparationClearanceStatusChanged"/>. It keeps the latest status
/// per separation by <c>ChangedAt</c> — an older event never overwrites a newer one — whether or not the settlement exists yet (a
/// settlement made later starts from it), and applies it to the settlement: none heard, <c>NotStarted</c> or <c>Open</c> hold it
/// «بانتظار براءة الذمة» (fail-closed); <c>Closed</c> lifts the clearance's hold (an estate's stays). Idempotent by the message (the
/// inbox); the separation's advisory lock orders it with the party that makes the settlement.
/// </summary>
public class SeparationClearanceStatusConsumer(PayrollDbContext db, ILogger<SeparationClearanceStatusConsumer> logger)
    : IConsumer<ISeparationClearanceStatusChanged>
{
    public async Task Consume(ConsumeContext<ISeparationClearanceStatusChanged> context)
    {
        var ct = context.CancellationToken;
        if (await db.ShouldSkipAsync(context, nameof(SeparationClearanceStatusConsumer), ct))
            return;

        var m = context.Message;
        if (db.Database.IsNpgsql() && db.Database.CurrentTransaction is not null)
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({PayrollRepository.SeparationLockKey(m.SeparationRecordId)})", ct);

        var status = Normalize(m.Status);
        var state = await db.SeparationClearanceStates.FirstOrDefaultAsync(s => s.SeparationRecordId == m.SeparationRecordId, ct);
        if (state is null)
        {
            state = new SeparationClearanceState
            {
                SeparationRecordId = m.SeparationRecordId,
                EmployeeId = m.EmployeeId,
                Status = status,
                OpenItems = Math.Max(0, m.OpenItems),
                ChangedAt = m.ChangedAt,
            };
            if (m.TenantId is Guid tenant && tenant != Guid.Empty)
                state.TenantId = tenant;
            db.SeparationClearanceStates.Add(state);
        }
        else if (m.ChangedAt > state.ChangedAt)
        {
            state.Status = status;
            state.OpenItems = Math.Max(0, m.OpenItems);
            state.ChangedAt = m.ChangedAt;
            state.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            logger.LogInformation(
                "Separation {SeparationRecordId}: a clearance event older than the one held changes nothing.", m.SeparationRecordId);
            await db.TryRecordAsync(context, nameof(SeparationClearanceStatusConsumer), ct);
            return;
        }

        var settlement = await db.EndOfServiceSettlements.FirstOrDefaultAsync(e => e.SeparationRecordId == m.SeparationRecordId, ct);
        if (settlement is not null && !settlement.IsLegacy)
        {
            settlement.ClearanceStatus = state.Status;
            EosSettlementRules.ApplyHolds(settlement);
            settlement.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        await db.TryRecordAsync(context, nameof(SeparationClearanceStatusConsumer), ct);
    }

    /// <summary>HR.Contracts' status names; anything else is not closed (fail-closed).</summary>
    private static string Normalize(string? status) => status switch
    {
        SeparationClearanceState.Closed => SeparationClearanceState.Closed,
        SeparationClearanceState.Open => SeparationClearanceState.Open,
        _ => SeparationClearanceState.NotStarted
    };
}
