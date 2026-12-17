using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Separation;

/// <summary>A business refusal of HR.Core's separation party (not retried): the party faults, and the saga opens an intervention.</summary>
public sealed class SeparationEffectException(string message) : InvalidOperationException(message);

/// <summary>
/// PLAN-63 (§1, G-SEP-05, G-SEP-13): HR.Core's part of a separation, done by its saga party so that a cancel undoes it.
/// <list type="bullet">
/// <item>The execution checks the status can change before it acknowledges, vacates the position the employee occupies with a
/// <c>Vacated</c> version carrying the decision's number, and keeps a <see cref="SeparationEffect"/> in the same save — idempotent by the
/// separation (a second delivery changes nothing).</item>
/// <item>The compensation occupies that position again — only it, and only while it is still vacant with no vacancy requisition open on
/// it; otherwise it refuses (someone else holds it, or a requisition waits), and a person decides in the intervention.</item>
/// </list>
/// The employee's status is not changed here: the completion does it (and a cancelled separation never completes). The unit's head and the
/// delegations are not touched (wave 2).
/// </summary>
public sealed class SeparationHrCoreEffectsService(
    HRCoreDbContext db,
    EstablishmentService establishment,
    IFundedPositionVersionService versions)
{
    public const string PositionTakenMessage = "المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل";
    public const string CompensationReason = "تعويض فصل ملغى";
    public const string RepairReason = "PLAN-63: إصلاح فصل سابق";
    public const string EmployeeMissingMessage = "الموظف غير موجود في HR.Core — لا يُنفَّذ طرف HR.Core.";

    public static string TransitionRefusedMessage(EmploymentStatus from, EmploymentStatus to) =>
        $"لا يمكن تطبيق إنهاء الخدمة في HR.Core: حالة الموظف «{from}» لا تنتقل إلى «{to}».";

    public static string VacatedEvidence(Guid positionId) => $"hrcore:vacated:{positionId:D}";

    public const string NoPositionEvidence = "hrcore:no-position";

    public async Task<string> ExecuteAsync(
        Guid separationRecordId, Guid employeeId, string? separationType, DateTime effectiveDate, string? decisionNumber, CancellationToken ct)
    {
        await LockEmployeeAsync(employeeId, ct);
        var done = await db.SeparationEffects.AsNoTracking().FirstOrDefaultAsync(e => e.SeparationRecordId == separationRecordId, ct);
        if (done is not null)
            return done.VacatedPositionId is Guid vacated ? VacatedEvidence(vacated) : NoPositionEvidence;

        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId, ct)
            ?? throw new SeparationEffectException(EmployeeMissingMessage);
        var target = EmploymentStatusRules.MapSeparationType(separationType);
        if (!EmploymentStatusRules.CanTransition(employee.CurrentStatus, target))
            throw new SeparationEffectException(TransitionRefusedMessage(employee.CurrentStatus, target));

        var position = await db.FundedPositions
            .Where(p => p.OccupantEmployeeId == employeeId && p.Status == FundedPositionStatus.Occupied)
            .OrderBy(p => p.PositionCode)
            .FirstOrDefaultAsync(ct);
        if (position is not null)
        {
            var vacate = establishment.VacatePosition(position);
            if (!vacate.Success)
                throw new SeparationEffectException(vacate.Error ?? "تعذر إخلاء المنصب.");
            await versions.AppendFromPositionAsync(
                position,
                EstablishmentOperationType.Vacated,
                await VersionDateAsync(position.Id, effectiveDate, ct),
                decisionReference: Truncate(decisionNumber, 100),
                ct: ct);
        }

        db.SeparationEffects.Add(new SeparationEffect
        {
            TenantId = employee.TenantId,
            SeparationRecordId = separationRecordId,
            EmployeeId = employeeId,
            VacatedPositionId = position?.Id,
            PreviousEmploymentStatus = employee.CurrentStatus,
            DecisionNumber = Truncate(decisionNumber, 64),
            ExecutedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return position is null ? NoPositionEvidence : VacatedEvidence(position.Id);
    }

    public async Task<string> CompensateAsync(Guid separationRecordId, Guid employeeId, CancellationToken ct)
    {
        await LockEmployeeAsync(employeeId, ct);
        var effect = await db.SeparationEffects.FirstOrDefaultAsync(
            e => e.SeparationRecordId == separationRecordId && e.EmployeeId == employeeId, ct);
        if (effect is null)
            return "hrcore:compensate-noop";
        if (effect.CompensatedAt is not null)
            return effect.VacatedPositionId is Guid given ? $"hrcore:reoccupied:{given:D}" : "hrcore:compensate-noop";
        if (effect.VacatedPositionId is not Guid positionId)
        {
            effect.CompensatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return "hrcore:compensate-noop";
        }

        var position = await db.FundedPositions.FirstOrDefaultAsync(p => p.Id == positionId, ct)
            ?? throw new SeparationEffectException(PositionTakenMessage);
        // PLAN-74 (P-6): the one definition of «free» — vacant, no occupant, no blocking requisition, no promotion's hold — under the
        // position's lock (a hold or a requisition deciding at the same time waits).
        await HR.Core.Infrastructure.Services.Establishment.FreePositions.LockAsync(db, positionId, ct);
        if (!await HR.Core.Infrastructure.Services.Establishment.FreePositions.IsFreeAsync(db, position, budgetYear: null, ct))
            throw new SeparationEffectException(PositionTakenMessage);

        var assign = establishment.AssignEmployee(position, effect.EmployeeId);
        if (!assign.Success)
            throw new SeparationEffectException(PositionTakenMessage);
        await versions.AppendFromPositionAsync(
            position,
            EstablishmentOperationType.Occupied,
            await VersionDateAsync(position.Id, DateTime.UtcNow, ct),
            decisionReference: Truncate(string.IsNullOrWhiteSpace(effect.DecisionNumber)
                ? CompensationReason
                : $"{CompensationReason}: {effect.DecisionNumber}", 100),
            ct: ct);
        effect.CompensatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return $"hrcore:reoccupied:{positionId:D}";
    }

    /// <summary>
    /// The repair (P-4): the positions still <c>Occupied</c> by an employee in a terminal status — listed, or vacated with a <c>Vacated</c>
    /// version «PLAN-63: إصلاح فصل سابق». Returns the positions it found.
    /// </summary>
    public async Task<IReadOnlyList<OrphanPosition>> VacateSeparatedAsync(bool apply, CancellationToken ct)
    {
        var terminal = new[]
        {
            EmploymentStatus.Terminated, EmploymentStatus.Retired, EmploymentStatus.Resigned,
            EmploymentStatus.Deceased, EmploymentStatus.Merged, EmploymentStatus.Anonymized
        };
        var rows = await (from p in db.FundedPositions
                          join e in db.Employees on p.OccupantEmployeeId equals e.Id
                          where p.Status == FundedPositionStatus.Occupied && terminal.Contains(e.CurrentStatus)
                          orderby p.PositionCode
                          select new { Position = p, e.Id, e.CurrentStatus })
            .ToListAsync(ct);
        var found = rows.Select(r => new OrphanPosition(r.Position.Id, r.Position.PositionCode, r.Id, r.CurrentStatus.ToString())).ToList();
        if (!apply)
            return found;

        foreach (var row in rows)
        {
            var vacate = establishment.VacatePosition(row.Position);
            if (!vacate.Success)
                continue;
            await versions.AppendFromPositionAsync(
                row.Position,
                EstablishmentOperationType.Vacated,
                await VersionDateAsync(row.Position.Id, DateTime.UtcNow, ct),
                decisionReference: RepairReason,
                ct: ct);
        }

        await db.SaveChangesAsync(ct);
        return found;
    }

    /// <summary>A new version starts no earlier than the open one (a separation's date can be before the last occupancy's version).</summary>
    private async Task<DateTime> VersionDateAsync(Guid positionId, DateTime wanted, CancellationToken ct)
    {
        var openFrom = await db.FundedPositionVersions.AsNoTracking()
            .Where(v => v.FundedPositionId == positionId && v.ValidTo == null)
            .OrderByDescending(v => v.ValidFrom)
            .Select(v => (DateTime?)v.ValidFrom)
            .FirstOrDefaultAsync(ct);
        var date = DateTime.SpecifyKind(wanted, wanted.Kind == DateTimeKind.Unspecified ? DateTimeKind.Utc : wanted.Kind).ToUniversalTime();
        return openFrom is DateTime from && from > date ? from : date;
    }

    /// <summary>One separation's work on an employee at a time (the bus runs up to eight commands of the endpoint at once).</summary>
    private async Task LockEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "Employees" WHERE "Id" = {employeeId} FOR UPDATE""", ct);
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max];
}

/// <summary>A position the repair found (P-4).</summary>
public sealed record OrphanPosition(Guid PositionId, string PositionCode, Guid EmployeeId, string EmployeeStatus);
