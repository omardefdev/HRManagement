using System.Diagnostics.Metrics;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Establishment;

/// <summary>PLAN-74 (P-9): <c>hrcore_movement_legacy_message_total{kind}</c> — an executed event of an earlier version, recorded nowhere.</summary>
public static class HrCoreMovementMetrics
{
    public const string MeterName = "HRManagement.HrCoreMovements";
    public const string LegacyCounterName = "hrcore_movement_legacy_message";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Legacy = Meter.CreateCounter<long>(
        LegacyCounterName, description: "Executed movement events of an earlier version (no grade code): nothing written in HR.Core");

    public static void CountLegacy(string kind) => Legacy.Add(1, new KeyValuePair<string, object?>("kind", kind));
}

/// <summary>A promotion as HR.Core records it (from <c>IPromotionExecuted</c> version 2).</summary>
public sealed record PromotionRecordCommand(
    Guid PromotionRequestId, Guid EmployeeId, string ToGradeCode, int? GradeStep, DateOnly EffectiveDate, Guid? HeldPositionId, string DecisionRef);

/// <summary>
/// PLAN-74 (P-6, P-9): HR.Core's side of an executed promotion, once — the grade, the step and the decision's date on the open employment
/// record (no line of notes), the held position occupied by the employee and the position he held before vacated, each through
/// <see cref="EstablishmentService"/> with its establishment log line, the hold turned into the occupancy. A second delivery finds the
/// record and the hold done and changes nothing.
/// </summary>
public sealed class PromotionRecordService(HRCoreDbContext db, EstablishmentService establishment, IFundedPositionVersionService versions)
{
    public const string PositionNotHeld = "المنصب المحجوز للترفيع لم يعد شاغراً؛ يحتاج تدخلاً في الملاك";
    public const string SupersededReason = "سُجّل للموظف ترفيع أحدث تاريخاً قبل وصول هذا الترفيع؛ أُفرج عن المنصب المحجوز له";

    /// <summary>True when something was recorded now; false when a previous delivery had done it.</summary>
    public async Task<bool> RecordAsync(PromotionRecordCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "Employees" WHERE "Id" = {c.EmployeeId} FOR UPDATE""", ct);

        var changed = false;
        var record = await db.EmploymentRecords
            .Where(r => r.EmployeeId == c.EmployeeId && r.EndDate == null)
            .OrderByDescending(r => r.StartDate)
            .FirstOrDefaultAsync(ct);
        // Review L2: a promotion decided before the one already recorded (its event arrived late) changes neither the grade nor the
        // position: its hold is released, so the position is free again.
        var hold = await db.PromotionPositionHolds.FirstOrDefaultAsync(h => h.PromotionRequestId == c.PromotionRequestId, ct);
        if (record is { GradeEffectiveFrom: DateOnly recorded } && record.GradePromotionRequestId != c.PromotionRequestId && c.EffectiveDate < recorded)
        {
            if (hold is not { State: PromotionPositionHoldState.Held })
                return false;
            hold.State = PromotionPositionHoldState.Released;
            hold.ReleasedAt = DateTime.UtcNow;
            hold.ReleaseReason = SupersededReason;
            await db.SaveChangesAsync(ct);
            return true;
        }

        if (record is not null && record.GradePromotionRequestId != c.PromotionRequestId)
        {
            record.PayGradeCode = c.ToGradeCode.Length > EmploymentRecord.GradeCodeMaxLength ? c.ToGradeCode[..EmploymentRecord.GradeCodeMaxLength] : c.ToGradeCode;
            record.GradeStep = c.GradeStep;
            record.GradeEffectiveFrom = c.EffectiveDate;
            record.GradePromotionRequestId = c.PromotionRequestId;
            changed = true;
        }

        if (hold is { State: PromotionPositionHoldState.Held, FundedPositionId: Guid held })
        {
            await FreePositions.LockAsync(db, held, ct);
            var position = await db.FundedPositions.FirstAsync(p => p.Id == held, ct);
            await db.Entry(position).ReloadAsync(ct);
            if (position.Status != FundedPositionStatus.Vacant || position.OccupantEmployeeId is not null)
                throw new InvalidOperationException(PositionNotHeld);

            var reference = Truncate($"ترفيع: {c.DecisionRef}", 100);
            var on = await VersionDateAsync(held, c.EffectiveDate, ct);
            // An employee holds one funded position: the one he held before is left.
            var before = await db.FundedPositions
                .Where(p => p.OccupantEmployeeId == c.EmployeeId && p.Status == FundedPositionStatus.Occupied && p.Id != held)
                .OrderBy(p => p.PositionCode)
                .ToListAsync(ct);
            foreach (var old in before)
            {
                if (establishment.VacatePosition(old).Success)
                    await versions.AppendFromPositionAsync(old, EstablishmentOperationType.Vacated, await VersionDateAsync(old.Id, c.EffectiveDate, ct),
                        decisionReference: reference, ct: ct);
            }

            if (!establishment.AssignEmployee(position, c.EmployeeId).Success)
                throw new InvalidOperationException(PositionNotHeld);
            await versions.AppendFromPositionAsync(position, EstablishmentOperationType.Occupied, on, decisionReference: reference, ct: ct);
            hold.State = PromotionPositionHoldState.Occupied;
            hold.OccupiedAt = DateTime.UtcNow;
            hold.VacatedPositionId = before.FirstOrDefault()?.Id;
            changed = true;
        }

        if (changed)
            await db.SaveChangesAsync(ct);
        return changed;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>The occupancy's version starts on the decision's date, never before the position's open version.</summary>
    private async Task<DateTime> VersionDateAsync(Guid positionId, DateOnly effective, CancellationToken ct)
    {
        var wanted = effective.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var openFrom = await db.FundedPositionVersions.AsNoTracking()
            .Where(v => v.FundedPositionId == positionId && v.ValidTo == null)
            .OrderByDescending(v => v.ValidFrom)
            .Select(v => (DateTime?)v.ValidFrom)
            .FirstOrDefaultAsync(ct);
        return openFrom is DateTime from && from > wanted ? from : wanted;
    }
}
