using System.Globalization;
using System.Text.Json;
using HRManagement.MessageContracts.Events;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;

namespace Payroll.Application.Services;

/// <summary>
/// PLAN-76 (P-7, P-10, D-76-2, D-76-3, D-76-4): Payroll's part of a typed disciplinary effect. The schedule's row is the claim (unique on the
/// decision); its deduction rows are the kind the calculation already reads — <c>DeductionRecord</c>s of the type <c>DisciplinaryDeduction</c>,
/// approved, with their due date, number, Arabic reason and a source reference naming the decision, the kind and the month — added in the same
/// save. The base is the active profile's base salary on the effect's day; the day's wage is the governing configuration's. An appeal brings
/// the rows to the standing effect once, and returns what a run applied by one positive adjustment. Nothing here saves: the caller's one save
/// carries the schedule, its rows and the receipt line.
/// </summary>
public sealed class DisciplinaryEffectScheduler(IPayrollRepository repository, IPayrollCalendar calendar)
{
    public const string DeductionType = "DisciplinaryDeduction";
    public const string NoProfileNote = "لا ملف راتب نشط للموظف يوم الأثر: لم يُجدول حسم";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string SourcePrefix(Guid actionId) => $"DISC:{actionId:N}:";

    public static string SourceReference(Guid actionId, DisciplinaryRowKind kind, DateOnly month) =>
        string.Create(CultureInfo.InvariantCulture, $"{SourcePrefix(actionId)}{(kind == DisciplinaryRowKind.Installment ? "I" : "S")}:{month:yyyyMM}");

    public static string RefundReference(Guid actionId, Guid appealId) => $"{SourcePrefix(actionId)}R:{appealId:N}";

    /// <summary>
    /// The schedule of a typed message, and its rows; null when the decision already has one (a second delivery: nothing). The caller saves,
    /// and treats a unique violation of <c>OneDisciplinarySchedule</c> as «already scheduled».
    /// </summary>
    public async Task<DisciplinaryDeductionSchedule?> ScheduleAsync(
        Guid actionId, Guid employeeId, Guid? tenantId, DisciplinaryEffectDto effect, DateOnly effectFrom, CancellationToken ct)
    {
        if (await repository.DisciplinaryDeductionSchedules.AnyAsync(s => s.ActionId == actionId, ct))
            return null;

        var schedule = new DisciplinaryDeductionSchedule
        {
            ActionId = actionId,
            EmployeeId = employeeId,
            EffectFrom = effectFrom,
            EffectJson = Truncate(JsonSerializer.Serialize(effect, Json), 4000),
            SanctionName = Truncate(effect.NameAr, 200)
        };
        if (tenantId is Guid tenant && tenant != Guid.Empty)
            schedule.TenantId = tenant;

        if (await BaseOnAsync(employeeId, ct) is not decimal baseSalary)
        {
            schedule.State = DisciplinaryScheduleState.NoActiveProfile;
            schedule.Notes = NoProfileNote;
            await repository.AddAsync(schedule, ct);
            return schedule;
        }

        var config = await ConfigurationOnAsync(effectFrom, ct);
        var pricing = await PricingAsync(config, ct);
        schedule.BaseSalary = baseSalary;

        var notes = new List<string>();
        var rows = new List<PlannedDisciplinaryRow>();
        if (effect.DeductionPercent is decimal percent && effect.DeductionMonths is int months)
        {
            var already = await InstallmentsByMonthAsync(employeeId, actionId, ct);
            var plan = DisciplinaryDeductionPlanner.Installments(baseSalary, percent, months, effect.MonthlyCapPercent,
                DisciplinaryDeductionPlanner.MonthOf(effectFrom), pricing.Calculated, m => already.GetValueOrDefault(m), pricing.Round);
            rows.AddRange(plan.Rows);
            notes.AddRange(plan.Notes);
        }

        if (effect.SuspensionDays is int days && days > 0)
        {
            var priced = await OtherSuspensionDaysAsync(employeeId, actionId, before: null, ct);
            rows.AddRange(Suspension(baseSalary, effectFrom, days, effect.SuspensionPayPercent ?? 0m, config, pricing, priced).Rows);
        }

        var count = rows.Count(r => r.Kind == DisciplinaryRowKind.Installment);
        foreach (var row in rows)
            await repository.AddAsync(Row(actionId, employeeId, schedule.TenantId, effect.NameAr, row, effect.DeductionMonths ?? count), ct);

        schedule.ScheduledTotal = rows.Sum(r => r.Amount);
        schedule.State = rows.Count == 0 ? DisciplinaryScheduleState.NothingToDeduct : DisciplinaryScheduleState.Scheduled;
        schedule.Notes = notes.Count == 0 ? null : Truncate(string.Join("؛ ", notes), 1000);
        await repository.AddAsync(schedule, ct);
        return schedule;
    }

    /// <summary>
    /// D-76-4, P-10: an appeal that modified or revoked an executed typed decision. Once per appeal (the schedule keeps it); a row no run applied
    /// is removed and the standing effect's rows still asked are written from the first open month; what a run applied beyond the standing
    /// effect returns by one positive adjustment that the first regular run takes. Null when this appeal was already applied. Throws when the
    /// schedule is not there yet: the effect's message is on its way, and the bus delivers this one again.
    /// </summary>
    public async Task<DisciplinaryDeductionSchedule?> ReviseAsync(
        Guid actionId, Guid appealId, DisciplinaryEffectDto? standing, CancellationToken ct)
    {
        var schedule = await repository.DisciplinaryDeductionSchedules.FirstOrDefaultAsync(s => s.ActionId == actionId, ct)
            ?? throw new InvalidOperationException($"No disciplinary schedule yet for decision {actionId:D}: the effect's message comes first.");
        if (schedule.RevisedByAppealId is not null)
            return null;

        schedule.RevisedByAppealId = appealId;
        schedule.RevisedAt = calendar.UtcNow;
        schedule.StandingEffectJson = standing is null ? null : Truncate(JsonSerializer.Serialize(standing, Json), 4000);
        schedule.State = standing is null ? DisciplinaryScheduleState.Revoked : DisciplinaryScheduleState.Revised;
        if (schedule.BaseSalary <= 0)
            return schedule;

        var prefix = SourcePrefix(actionId);
        var rows = await repository.DeductionRecords
            .Where(d => d.EmployeeId == schedule.EmployeeId && d.SourceReference != null && d.SourceReference.StartsWith(prefix)
                && d.DeductionType == DeductionType)
            .ToListAsync(ct);
        var existing = rows.Select(r => new ExistingDisciplinaryRow(
                r.SourceReference!.Contains(":S:", StringComparison.Ordinal) ? DisciplinaryRowKind.SuspensionDays : DisciplinaryRowKind.Installment,
                r.InstallmentNumber ?? 0,
                r.DueDate is DateOnly due ? DisciplinaryDeductionPlanner.MonthOf(due) : default,
                r.Amount,
                r.AppliedInRunId is not null || r.SettledBySettlementId is not null))
            .ToList();

        var config = await ConfigurationOnAsync(schedule.EffectFrom, ct);
        var pricing = await PricingAsync(config, ct);
        var firstOpen = DisciplinaryDeductionPlanner.FirstOpenMonth(calendar.FirstDayOfCurrentMonth, pricing.Calculated);
        var none = new DisciplinaryDeductionPlan([], []);
        var standingInstallments = standing is { DeductionPercent: decimal percent, DeductionMonths: int months }
            ? DisciplinaryDeductionPlanner.Installments(schedule.BaseSalary, percent, months, standing.MonthlyCapPercent,
                DisciplinaryDeductionPlanner.MonthOf(schedule.EffectFrom), _ => false, _ => 0m, pricing.Round)
            : none;
        var standingSuspension = standing is { SuspensionDays: int days } && days > 0
            ? Suspension(schedule.BaseSalary, schedule.EffectFrom, days, standing.SuspensionPayPercent ?? 0m, config, pricing with { Calculated = _ => false },
                await OtherSuspensionDaysAsync(schedule.EmployeeId, actionId, before: schedule, ct))
            : none;
        // An appeal never makes a penalty heavier: each kind of the standing effect asks at most what the original of that kind asked (none
        // when it had none — a suspension or a deduction an appeal adds is not priced).
        standingInstallments = DisciplinaryDeductionPlanner.TrimTo(standingInstallments,
            existing.Where(r => r.Kind == DisciplinaryRowKind.Installment).Sum(r => r.Amount));
        standingSuspension = DisciplinaryDeductionPlanner.TrimTo(standingSuspension,
            existing.Where(r => r.Kind == DisciplinaryRowKind.SuspensionDays).Sum(r => r.Amount));
        var already = await InstallmentsByMonthAsync(schedule.EmployeeId, actionId, ct);
        var cap = standing?.MonthlyCapPercent ?? 0m;
        var revision = DisciplinaryDeductionPlanner.Revise(existing, standingInstallments, standingSuspension, schedule.BaseSalary, cap,
            firstOpen, pricing.Calculated, m => already.GetValueOrDefault(m), pricing.Round);

        foreach (var free in rows.Where(r => r.AppliedInRunId is null && r.SettledBySettlementId is null))
            repository.Remove(free);
        var count = standing?.DeductionMonths ?? 0;
        foreach (var row in revision.Remaining)
            await repository.AddAsync(Row(actionId, schedule.EmployeeId, schedule.TenantId, standing?.NameAr ?? schedule.SanctionName, row, count), ct);

        if (revision.Refund > 0)
        {
            var refund = new PayrollAdjustment
            {
                EmployeeId = schedule.EmployeeId,
                Amount = revision.Refund,
                // Approved and of the system by the entity's defaults (PLAN-54: only the manual input commands set them).
                AdjustmentReason = $"استرداد حسم تأديبي بعد الاستئناف — {schedule.SanctionName} — {RefundReference(actionId, appealId)}"
            };
            if (schedule.TenantId != Guid.Empty)
                refund.TenantId = schedule.TenantId;
            await repository.AddAsync(refund, ct);
            schedule.RefundAdjustmentId = refund.Id;
            schedule.RefundAmount = revision.Refund;
        }

        if (revision.Notes.Count > 0)
            schedule.Notes = Truncate(string.Join("؛ ", new[] { schedule.Notes }.Where(n => n is not null).Concat(revision.Notes)), 1000);
        return schedule;
    }

    private static DeductionRecord Row(Guid actionId, Guid employeeId, Guid tenantId, string sanctionName, PlannedDisciplinaryRow row, int installments)
    {
        var record = new DeductionRecord
        {
            EmployeeId = employeeId,
            DeductionType = DeductionType,
            Amount = row.Amount,
            DueDate = row.DueMonth,
            InstallmentNumber = row.Number,
            SourceReference = SourceReference(actionId, row.Kind, row.Kind == DisciplinaryRowKind.Installment ? row.DueMonth : row.SourceMonth),
            Reason = row.Kind == DisciplinaryRowKind.Installment
                ? Truncate($"{sanctionName} — القسط {row.Number} من {Math.Max(installments, row.Number)}", 200)
                : Truncate(string.Create(CultureInfo.InvariantCulture, $"{sanctionName} — أيام الوقف غير المدفوعة ({row.Days} يوم) — {row.SourceMonth:yyyy-MM}"), 200)
            // Approved and of the system by the entity's defaults (PLAN-54: only the manual input commands set them).
        };
        if (tenantId != Guid.Empty)
            record.TenantId = tenantId;
        return record;
    }

    private DisciplinaryDeductionPlan Suspension(
        decimal baseSalary, DateOnly start, int days, decimal kept, PayrollConfiguration? config, Pricing pricing, Func<DateOnly, bool>? priced) =>
        DisciplinaryDeductionPlanner.Suspension(baseSalary, start, days, kept,
            config?.ProrationDaysBasis == ProrationDaysBasis.Calendar30,
            config is { DailyRateDivisor: > 0 } c ? c.DailyRateDivisor : 30,
            (from, to) => PayrollPeriodRules.CountWorkingDays(from, to, config,
                PayrollRunCalculationSupport.BuildHolidaySet(from, to, pricing.Holidays)),
            pricing.Calculated,
            pricing.Round,
            excluded: priced);

    /// <summary>
    /// The review of PLAN-76: the days the employee's other suspensions already price, so an overlap is priced once — by the suspension
    /// scheduled first. A schedule counts while it priced its days (a base, a suspension not on full pay) and was not revoked; a revised one by
    /// the standing days, never more than its original's. <paramref name="before"/>: only the schedules made before it (an appeal's revision
    /// keeps the order the first pricing followed); null: all of them. Null when there is none.
    /// </summary>
    private async Task<Func<DateOnly, bool>?> OtherSuspensionDaysAsync(
        Guid employeeId, Guid exceptAction, DisciplinaryDeductionSchedule? before, CancellationToken ct)
    {
        var others = await repository.DisciplinaryDeductionSchedules.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.ActionId != exceptAction && s.BaseSalary > 0
                && (s.State == DisciplinaryScheduleState.Scheduled || s.State == DisciplinaryScheduleState.Revised))
            .Select(s => new { s.Id, s.CreatedAt, s.EffectFrom, s.EffectJson, s.StandingEffectJson, s.RevisedByAppealId })
            .ToListAsync(ct);
        var windows = new List<(DateOnly From, DateOnly To)>();
        foreach (var other in others)
        {
            if (before is not null
                && (other.CreatedAt > before.CreatedAt || (other.CreatedAt == before.CreatedAt && other.Id.CompareTo(before.Id) >= 0)))
                continue;
            var original = ReadEffect(other.EffectJson);
            if (original is not { SuspensionDays: int days } || days <= 0 || (original.SuspensionPayPercent ?? 0m) >= 100m)
                continue;
            if (other.RevisedByAppealId is not null)
                days = Math.Min(days, ReadEffect(other.StandingEffectJson)?.SuspensionDays ?? 0);
            if (days > 0)
                windows.Add((other.EffectFrom, other.EffectFrom.AddDays(days - 1)));
        }

        return windows.Count == 0 ? null : day => windows.Any(w => day >= w.From && day <= w.To);
    }

    private static DisciplinaryEffectDto? ReadEffect(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<DisciplinaryEffectDto>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Pricing(Func<DateOnly, bool> Calculated, Func<decimal, decimal> Round, IReadOnlyList<OfficialHoliday> Holidays);

    /// <summary>The configuration's rounding, its holidays, and which months already have a calculated regular run.</summary>
    private async Task<Pricing> PricingAsync(PayrollConfiguration? config, CancellationToken ct)
    {
        var holidays = config is null ? [] : (await PayrollFrameworkReferenceData.LoadAsync(repository, config, ct)).Holidays;
        var calculatedMonths = await CalculatedMonthsAsync(ct);
        return new Pricing(m => calculatedMonths.Contains(DisciplinaryDeductionPlanner.MonthOf(m)),
            value => config?.RoundMoney(value) ?? decimal.Round(value, 2, MidpointRounding.AwayFromZero),
            holidays);
    }

    /// <summary>The months of the live regular runs past their draft (PLAN-57's «calculated», <see cref="PayrollAttendanceFreeze"/>).</summary>
    private async Task<HashSet<DateOnly>> CalculatedMonthsAsync(CancellationToken ct)
    {
        var from = calendar.FirstDayOfCurrentMonth.AddMonths(-24).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var runs = await repository.PayrollRuns.AsNoTracking()
            .Where(r => r.RunType == PayrollRunType.Regular && r.PeriodEnd >= from)
            .Select(r => new { r.PeriodStart, r.PeriodEnd, r.Status })
            .ToListAsync(ct);
        var months = new HashSet<DateOnly>();
        foreach (var run in runs.Where(r => PayrollAttendanceFreeze.IsCalculated(r.Status)))
        {
            for (var m = DisciplinaryDeductionPlanner.MonthOf(DateOnly.FromDateTime(run.PeriodStart));
                 m <= DateOnly.FromDateTime(run.PeriodEnd);
                 m = m.AddMonths(1))
                months.Add(m);
        }

        return months;
    }

    /// <summary>The employee's disciplinary installments by due month, of every decision but <paramref name="exceptAction"/>.</summary>
    private async Task<Dictionary<DateOnly, decimal>> InstallmentsByMonthAsync(Guid employeeId, Guid exceptAction, CancellationToken ct)
    {
        var own = SourcePrefix(exceptAction);
        var rows = await repository.DeductionRecords.AsNoTracking()
            .Where(d => d.EmployeeId == employeeId && d.DeductionType == DeductionType && d.SourceReference != null
                && d.SourceReference.StartsWith("DISC:") && d.SourceReference.Contains(":I:") && !d.SourceReference.StartsWith(own)
                && d.DueDate != null && d.ApprovalStatus == ManualInputApprovalStatus.Approved)
            .Select(d => new { d.DueDate, d.Amount })
            .ToListAsync(ct);
        return rows.GroupBy(r => DisciplinaryDeductionPlanner.MonthOf(r.DueDate!.Value)).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
    }

    /// <summary>
    /// The base salary of the employee's active pay profile — the effect's day is the day the message was staged, so the profile active now —
    /// as a run resolves it (the profile's, else its grade's). None, or no base: null.
    /// </summary>
    private async Task<decimal?> BaseOnAsync(Guid employeeId, CancellationToken ct)
    {
        var active = await repository.GetActiveProfileAsync(employeeId, ct);
        if (active is null)
            return null;
        var grade = active.PayGradeId is Guid gradeId
            ? await repository.PayGrades.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gradeId, ct)
            : null;
        var baseSalary = EmployeePayProfileRules.ResolveBaseSalary(active, grade);
        return baseSalary > 0 ? baseSalary : null;
    }

    private Task<PayrollConfiguration?> ConfigurationOnAsync(DateOnly day, CancellationToken ct) =>
        repository.GetPublishedConfigurationForPeriodAsync(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), ct);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
