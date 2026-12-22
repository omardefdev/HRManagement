using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Services.Discipline;

/// <summary>PLAN-76 (P-8): a sanction in force, as the movement services read it (no free text).</summary>
public sealed record ActiveSanctionAnswer(
    Guid ActionId,
    string SanctionCode,
    string SanctionName,
    string Category,
    DateOnly EffectFrom,
    DateOnly? SuspensionLastDay,
    DateOnly? PromotionBlockedUntil,
    DateOnly? RaiseBlockedUntil,
    DateOnly? ErasureDueOn,
    bool IsLab);

/// <summary>
/// PLAN-76 (P-8, P-10, D-76-3): the sanction in force in HR.Core. The effect's message writes one row per decision and, for a suspension,
/// sets <c>Suspended</c> with its history row and <c>IEmployeeStatusChanged</c> in the same save (an employee who is not Active keeps his
/// status, and the row says why). The return job brings him back the day after the last day — once, only if he is still Suspended and no other
/// sanction suspends him. An appeal that revokes or lightens an executed decision ends the row or gives it the standing effect's dates (from the
/// first effect's day), and lifts a suspension the standing effect does not hold at once — once per appeal. Every day is Damascus's.
/// </summary>
public sealed class DisciplinarySanctionService(
    HRCoreDbContext db,
    EmployeeIntegrationService integration,
    TimeProvider clock,
    ILogger<DisciplinarySanctionService> logger)
{
    public const string ReturnReason = "انتهاء الوقف عن العمل بقرار تأديبي";
    public const string LiftReason = "رفع الوقف عن العمل بقرار الاستئناف";

    public DateOnly Today() => DateOnly.FromDateTime(HrLocalTime.ToLocal(clock.GetUtcNow().UtcDateTime, HrLocalTime.DefaultZone));

    public static string SuspendReason(string sanctionName) => Bounded($"وقف عن العمل بقرار تأديبي: {sanctionName}", 450);

    /// <summary>The effect's message: null when the decision already has its row (a second delivery does nothing).</summary>
    public async Task<ActiveSanction?> ApplyEffectAsync(
        Guid actionId, Guid employeeId, DisciplinaryEffectDto effect, DateOnly effectFrom, CancellationToken ct)
    {
        if (await db.ActiveSanctions.AnyAsync(s => s.ActionId == actionId, ct))
            return null;

        var row = new ActiveSanction
        {
            ActionId = actionId,
            EmployeeId = employeeId,
            EffectFrom = effectFrom,
            IsLab = effect.IsLab,
            LegalReference = Bounded($"{effect.LegalSourceId} — المادة {effect.Article}", 140)
        };
        Take(row, effect);
        db.ActiveSanctions.Add(row);

        if (row.SuspensionLastDay is DateOnly last)
        {
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId, ct);
            if (employee is null)
            {
                row.Note = "الموظف غير موجود في الموارد البشرية: لم يُوقف";
            }
            else if (employee.CurrentStatus == EmploymentStatus.Suspended && employee.DisciplinarySuspendedUntil is DateOnly until)
            {
                // Already suspended by another sanction: this one suspends him too, to the later of the two last days.
                row.SuspensionApplied = true;
                employee.DisciplinarySuspendedUntil = until > last ? until : last;
            }
            else if (employee.CurrentStatus != EmploymentStatus.Active)
            {
                row.Note = Bounded($"لم يُوقف: حالة الموظف يوم الأثر «{employee.CurrentStatus}» وليست «في الخدمة»", 300);
            }
            else
            {
                await MoveAsync(employee, EmploymentStatus.Suspended, SuspendReason(row.SanctionName), ct);
                employee.DisciplinarySuspendedUntil = last;
                row.SuspensionApplied = true;
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Disciplinary sanction of decision {ActionId} is in force from {EffectFrom}.", actionId, effectFrom);
        return row;
    }

    /// <summary>
    /// An appeal that revoked or modified an executed typed decision. Null when this appeal was already applied. Throws when the row is not
    /// there yet: the effect's message is on its way, and the bus delivers this one again.
    /// </summary>
    public async Task<ActiveSanction?> ApplyAppealAsync(
        Guid actionId, Guid appealId, string outcome, DisciplinaryEffectDto? standing, CancellationToken ct)
    {
        var row = await db.ActiveSanctions.FirstOrDefaultAsync(s => s.ActionId == actionId, ct)
            ?? throw new InvalidOperationException($"No sanction row yet for decision {actionId:D}: the effect's message comes first.");
        if (row.RevisedByAppealId is not null)
            return null;

        var today = Today();
        var originalLast = row.SuspensionLastDay;
        var originalPromotion = row.PromotionBlockedUntil;
        var originalRaise = row.RaiseBlockedUntil;
        var originalErasure = row.ErasureDueOn;
        row.RevisedByAppealId = appealId;
        row.RevisionOutcome = Bounded(outcome, 16);
        if (standing is null)
        {
            row.EndedOn = today;
            row.PromotionBlockedUntil = null;
            row.RaiseBlockedUntil = null;
        }
        else
        {
            Take(row, standing);
            // An appeal never makes a penalty heavier: it adds no block and lengthens none, and never puts the erasure later.
            row.PromotionBlockedUntil = Earlier(originalPromotion, row.PromotionBlockedUntil);
            row.RaiseBlockedUntil = Earlier(originalRaise, row.RaiseBlockedUntil);
            row.ErasureDueOn = originalErasure is DateOnly erasure && (row.ErasureDueOn is null || row.ErasureDueOn > erasure)
                ? erasure
                : row.ErasureDueOn;
        }

        // Nor does it add a suspension or lengthen one. The days he was suspended stay on the row (they left his attendance); a standing
        // effect with no suspension ends it today.
        var standingLast = standing?.SuspensionDays is int days && days > 0 ? row.EffectFrom.AddDays(days - 1) : (DateOnly?)null;
        standingLast = Earlier(originalLast, standingLast);
        row.SuspensionLastDay = standingLast ?? originalLast;

        // A suspension the standing effect does not hold (none, or one whose last day has already passed) is lifted at once.
        var holdsToday = standingLast is DateOnly last && last >= today;
        if (row.SuspensionApplied && row.SuspensionEndedOn is null && !holdsToday)
        {
            row.SuspensionEndedOn = today;
            await ReturnIfFreeAsync(row, LiftReason, today, ct);
        }
        else if (row.SuspensionApplied && row.SuspensionEndedOn is null && holdsToday)
        {
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == row.EmployeeId, ct);
            if (employee is not null)
                employee.DisciplinarySuspendedUntil = await SuspendedUntilAsync(row.EmployeeId, row, today, ct);
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Disciplinary sanction of decision {ActionId}: appeal {AppealId} applied ({Outcome}).", actionId, appealId, outcome);
        return row;
    }

    /// <summary>One pass in the current agency: every applied suspension whose last day has passed returns — once. Returns how many.</summary>
    public async Task<int> RunReturnsAsync(CancellationToken ct = default)
    {
        var today = Today();
        var due = await db.ActiveSanctions.AsNoTracking()
            .Where(s => s.SuspensionApplied && s.SuspensionEndedOn == null && s.SuspensionLastDay != null && s.SuspensionLastDay < today)
            .OrderBy(s => s.SuspensionLastDay)
            .Select(s => s.Id)
            .Take(500)
            .ToListAsync(ct);

        var returned = 0;
        foreach (var id in due)
        {
            db.ChangeTracker.Clear();
            var row = await db.ActiveSanctions.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (row is null || row.SuspensionEndedOn is not null || row.SuspensionLastDay is not DateOnly last || last >= today)
                continue;
            row.SuspensionEndedOn = last.AddDays(1);
            await ReturnIfFreeAsync(row, ReturnReason, today, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                returned++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // An appeal lifted it at the same moment: the next pass reads it again.
                logger.LogWarning("Disciplinary sanction {SanctionId} changed during its return; left for the next pass.", id);
            }
        }

        db.ChangeTracker.Clear();
        return returned;
    }

    /// <summary>The sanctions in force on <paramref name="day"/> (not ended, not erased), for the movement services.</summary>
    public async Task<IReadOnlyList<ActiveSanctionAnswer>> InForceAsync(Guid employeeId, DateOnly day, CancellationToken ct = default)
    {
        var rows = await db.ActiveSanctions.AsNoTracking().Where(s => s.EmployeeId == employeeId).ToListAsync(ct);
        return rows.Where(r => r.InForceOn(day))
            .OrderBy(r => r.EffectFrom)
            .Select(r => new ActiveSanctionAnswer(r.ActionId, r.SanctionCode, r.SanctionName, r.Category, r.EffectFrom, r.SuspensionLastDay,
                r.PromotionBlockedUntil, r.RaiseBlockedUntil, r.ErasureDueOn, r.IsLab))
            .ToList();
    }

    /// <summary>
    /// Back to Active when he is still Suspended and no other sanction still suspends him; his suspension's end is kept otherwise. Stages the
    /// status message: the caller's one save commits it with the row.
    /// </summary>
    [StagesOutboxMessages]
    private async Task ReturnIfFreeAsync(ActiveSanction row, string reason, DateOnly today, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == row.EmployeeId, ct);
        if (employee is null)
            return;
        var until = await SuspendedUntilAsync(row.EmployeeId, row, today, ct);
        employee.DisciplinarySuspendedUntil = until;
        if (until is null && employee.CurrentStatus == EmploymentStatus.Suspended)
            await MoveAsync(employee, EmploymentStatus.Active, reason, ct);
    }

    /// <summary>The latest last day of the employee's other applied suspensions still in force today (this row excluded), or null.</summary>
    private async Task<DateOnly?> SuspendedUntilAsync(Guid employeeId, ActiveSanction current, DateOnly today, CancellationToken ct)
    {
        var others = await db.ActiveSanctions.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.Id != current.Id && s.SuspensionApplied && s.SuspensionEndedOn == null
                && s.SuspensionLastDay != null && s.SuspensionLastDay >= today)
            .Select(s => s.SuspensionLastDay)
            .ToListAsync(ct);
        if (current.SuspensionApplied && current.SuspensionEndedOn is null && current.SuspensionLastDay is DateOnly mine && mine >= today)
            others.Add(mine);
        return others.Count == 0 ? null : others.Max();
    }

    /// <summary>The status change with its history row and its message, staged: the caller's one save commits all three.</summary>
    [StagesOutboxMessages]
    private async Task MoveAsync(Employee employee, EmploymentStatus target, string reason, CancellationToken ct)
    {
        var old = employee.CurrentStatus;
        var history = new List<EmploymentStatusHistory>();
        var (ok, error) = EmployeeLifecycleService.TryChangeStatus(employee, target, reason, changedBy: null, history, StatusChangeSource.DisciplinarySanction);
        if (!ok)
        {
            logger.LogWarning("Disciplinary sanction: employee {EmployeeId} could not move to {Target}: {Error}", employee.Id, target, error);
            return;
        }

        foreach (var entry in history)
            db.EmploymentStatusHistories.Add(entry);
        await integration.PublishStatusChangedIfNeededAsync(employee, old, target, reason, ct);
    }

    /// <summary>The effect's code, name, category and dates, all counted from the row's (first) effect's day.</summary>
    private static void Take(ActiveSanction row, DisciplinaryEffectDto effect)
    {
        row.SanctionCode = Bounded(effect.Code, 32);
        row.SanctionName = Bounded(effect.NameAr, 200);
        row.Category = Bounded(effect.Category, 16);
        row.SuspensionLastDay = effect.SuspensionDays is int days && days > 0 ? row.EffectFrom.AddDays(days - 1) : null;
        row.PromotionBlockedUntil = effect.PromotionBlockMonths is int p && p > 0 ? row.EffectFrom.AddMonths(p).AddDays(-1) : null;
        row.RaiseBlockedUntil = effect.RaiseBlockMonths is int r && r > 0 ? row.EffectFrom.AddMonths(r).AddDays(-1) : null;
        row.ErasureDueOn = effect.ErasureMonths is int e && e > 0 ? row.EffectFrom.AddMonths(e) : null;
    }

    private static string Bounded(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>The standing day, never later than the original's; none when the original had none.</summary>
    private static DateOnly? Earlier(DateOnly? original, DateOnly? standing) =>
        original is not DateOnly first || standing is not DateOnly second ? null : (second < first ? second : first);
}

/// <summary>
/// PLAN-76 (P-8): the days a suspension took from each employee's working days in a period — to the day before it ended (its return, or
/// an appeal's lift), or to its last day while it lasts (<see cref="ActiveSanction.SuspendedDays"/>) — so an agency that counts unrecorded days as absence does not deduct them a second time (Payroll prices them as unpaid days).
/// The two places that compute an attendance summary give the calculator <see cref="SuspensionFreeCalendar"/>; the calculator is unchanged.
/// </summary>
public static class DisciplinarySuspendedDays
{
    public static async Task<IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>>> ForAsync(
        HRCoreDbContext db, IReadOnlyCollection<Guid> employeeIds, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct = default)
    {
        var rows = await db.ActiveSanctions.AsNoTracking()
            .Where(s => employeeIds.Contains(s.EmployeeId) && s.SuspensionApplied && s.SuspensionLastDay != null && s.EffectFrom <= periodEnd
                && (s.SuspensionLastDay >= periodStart || s.SuspensionEndedOn > periodStart))
            .ToListAsync(ct);
        var result = new Dictionary<Guid, IReadOnlySet<DateOnly>>();
        foreach (var group in rows.GroupBy(r => r.EmployeeId))
        {
            var days = new HashSet<DateOnly>();
            foreach (var row in group)
            {
                if (row.SuspendedDays() is not (DateOnly from, DateOnly to))
                    continue;
                for (var d = from > periodStart ? from : periodStart; d <= to && d <= periodEnd; d = d.AddDays(1))
                    days.Add(d);
            }

            result[group.Key] = days;
        }

        return result;
    }
}

/// <summary>PLAN-76 (P-8): the attendance calendar without an employee's suspended days.</summary>
public sealed class SuspensionFreeCalendar(IAttendanceWorkingDays inner, IReadOnlySet<DateOnly> suspended) : IAttendanceWorkingDays
{
    public bool IsWorkingDay(DateOnly date) => inner.IsWorkingDay(date) && !suspended.Contains(date);

    /// <summary>The employee's calendar: the agency's, less his suspended days when there are any.</summary>
    public static IAttendanceWorkingDays For(IAttendanceWorkingDays inner, IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> suspended, Guid employeeId) =>
        suspended.TryGetValue(employeeId, out var days) && days.Count > 0 ? new SuspensionFreeCalendar(inner, days) : inner;
}
