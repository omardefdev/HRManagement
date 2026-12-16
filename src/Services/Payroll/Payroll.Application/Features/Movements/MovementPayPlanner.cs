using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;

namespace Payroll.Application.Features.Movements;

/// <summary>PLAN-73: the Arabic texts of a movement's pay effect (a refusal faults the party with its text).</summary>
public static class MovementPayMessages
{
    public const string FutureDate = "تاريخ نفاذ الحركة لم يحن بعد؛ لا يُطبَّق أثرها المالي قبله";
    public const string TargetGradeNotFound = "الدرجة المطلوبة غير موجودة في سلّم الرواتب النافذ في بداية سريان الأثر";
    public const string CompensationInSettledMonth = "التعويض يمس شهراً محسوماً في الرواتب؛ يحتاج مراجعة يدوية";
    public const string StaleEstimate = "التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد جديد";
    public const string MissingEstimate = "لا تقدير معتمد للأثر المالي لهذا النقل؛ يلزم اعتماد جديد";
    public const string ChangedSinceTransfer = "تغيّر ملف الأجر بعد النقل؛ التعويض يحتاج مراجعة يدوية";
    public const string SecondmentNoEffect = "لا أثر مالي حتى يُعتمد قانونياً";
    public const string NothingChanges = "لا تغيير في الأجر ولا في الوحدة أو النظام";
    public const string NoProfileNoEffect = "لا ملف أجر فعّال للموظف؛ لا أثر مالي للنقل";
    public const string CompensatedBeforeApplied = "عُوّضت الحركة قبل تطبيق أثرها المالي";
    public const string CannotRestoreEmpty = "لا يعيد التعويض قيمة كانت فارغة في ملف الأجر؛ التعويض يحتاج مراجعة يدوية";

    /// <summary>
    /// The exception's path, shown to the approver: a difference the grade does not justify is a manual salary-change request in Payroll,
    /// approved by a second person (PLAN-53).
    /// </summary>
    public const string ManualException = "فرق لا تبرره الدرجة يُطلب بطلب تغيير راتب يدوي في الرواتب، ويعتمده شخص ثانٍ";

    /// <summary>PLAN-74 (P-4): no grade to promote from — no active profile, or a profile without a grade.</summary>
    public const string NoGrade = "لا درجة للموظف في الرواتب؛ تُستكمل بطلب تغيير راتب أو بالاستيراد";

    /// <summary>PLAN-74 (P-4): the employee's grade is not in the scale in force, so «higher» cannot be told.</summary>
    public const string GradeNotInForce = "درجة الموظف غير موجودة في سلّم الرواتب النافذ؛ لا تُعرف الدرجات الأعلى منها";
}

/// <summary>
/// PLAN-74 (P-4): where an employee stands in the scale on a date — his grade in force, the day he entered it and whether that day is
/// reliable (a version applied by a decision, D-74-1), and the higher grades of the scale in force (by scale value).
/// </summary>
public sealed record MovementGradeStanding(
    string? Refusal, PayGrade? Grade, DateOnly? EnteredOn, bool EnteredOnReliable, IReadOnlyList<PayGrade> HigherGrades)
{
    public static MovementGradeStanding Refuse(string reason) => new(reason, null, null, false, []);
}

/// <summary>
/// PLAN-73 (P-5, P-6, P-8): a transfer's pay effect as Payroll computes it — for the estimate the approver sees and for the party step that
/// applies it, by the same rules (<see cref="MovementPayRules"/>, the applier's bounds, its settled month and its <c>CheckAsync</c>). Reads
/// only.
/// </summary>
public sealed record MovementPayPlan
{
    public string? Refusal { get; init; }
    public bool Refused => Refusal is not null;

    /// <summary>The refusal is «no active profile» (the employee is paid nothing yet).</summary>
    public bool NoActiveProfile { get; init; }

    public Guid? ProfileId { get; init; }
    public DateOnly EffectiveDate { get; init; }

    public Guid? CurrentGradeId { get; init; }
    public string? CurrentGradeCode { get; init; }

    /// <summary>The base the employee is paid now (a profile without its own salary is paid its grade's scale value).</summary>
    public decimal CurrentBase { get; init; }

    /// <summary>The base the profile stores (0 when it takes the grade's scale value).</summary>
    public decimal StoredBase { get; init; }

    public Guid? NewGradeId { get; init; }
    public string? NewGradeCode { get; init; }
    public decimal NewBase { get; init; }
    public decimal Difference => NewBase - CurrentBase;

    public Guid? CurrentOrgUnitId { get; init; }
    public Guid? NewOrgUnitId { get; init; }
    public string? CurrentRegimeCode { get; init; }
    public string? NewRegimeCode { get; init; }

    /// <summary>The first day the new version holds (P-6).</summary>
    public DateOnly StartsFrom { get; init; }

    /// <summary>The version starts after a month settled for the employee (the decision's month, or the next ones).</summary>
    public bool SkipsSettledMonth { get; init; }

    public MovementPendingDifference? Pending { get; init; }

    public bool ChangesGrade => NewGradeId is not null && NewGradeId != CurrentGradeId;
    public bool ChangesBase => ChangesGrade && NewBase != StoredBase;
    public bool ChangesUnit => NewOrgUnitId is not null && NewOrgUnitId != CurrentOrgUnitId;
    public bool ChangesRegime => NewRegimeCode is not null && !string.Equals(NewRegimeCode, CurrentRegimeCode, StringComparison.Ordinal);
    public bool ChangesAnything => ChangesGrade || ChangesUnit || ChangesRegime;

    public static MovementPayPlan Refuse(string reason, DateOnly effectiveDate, bool noActiveProfile = false) =>
        new() { Refusal = reason, EffectiveDate = effectiveDate, NoActiveProfile = noActiveProfile };
}

public sealed class MovementPayPlanner(
    IPayrollRepository repository,
    PayProfileChangeRules rules,
    IPayProfileChangeApplier applier,
    IPayrollCalendar calendar)
{
    /// <summary>The months searched for the first open one; a longer run of settled months is refused as no open month.</summary>
    private const int MaxMonthsSkipped = 120;

    /// <param name="forExecution">At the execution the decision's date must be reached; the estimate before the approval may be ahead.</param>
    public async Task<MovementPayPlan> PlanTransferAsync(
        Guid employeeId,
        DateOnly effectiveDate,
        string? targetGradeCode,
        Guid? toOrgUnitId,
        string? regimeCode,
        bool forExecution,
        CancellationToken ct)
    {
        if (forExecution && effectiveDate > calendar.Today)
            return MovementPayPlan.Refuse(MovementPayMessages.FutureDate, effectiveDate);

        var profile = await repository.EmployeePayProfiles.AsNoTracking()
            .Include(p => p.PayGrade)
            .FirstOrDefaultAsync(p => p.EmployeeId == employeeId && p.IsActive, ct);
        if (profile is null)
            return MovementPayPlan.Refuse(PayProfileChangeMessages.NoActiveProfile, effectiveDate, noActiveProfile: true);
        // The decision's date itself may fall before the active version: a second transfer in one month finds the first one's version
        // starting on the next month's first day. The date the new version takes is checked below, by the applier's own rule.

        // P-6: a month's run reads one version; the version starts on a month's first day, after any month settled for the employee.
        var start = MovementPayRules.FirstCandidateStart(effectiveDate);
        var skipped = 0;
        while (await rules.FindBlockingRunAsync(employeeId, start, ct) is not null)
        {
            if (++skipped > MaxMonthsSkipped)
                return MovementPayPlan.Refuse(PayProfileChangeMessages.FrozenMonth(start), effectiveDate);
            start = MovementPayRules.FirstOfNextMonth(start);
        }

        var currentBase = EmployeePayProfileRules.ResolveBaseSalary(profile, profile.PayGrade);
        var code = string.IsNullOrWhiteSpace(targetGradeCode) ? null : targetGradeCode.Trim();
        PayGrade? target = null;
        if (code is not null && !string.Equals(code, profile.PayGrade?.GradeCode, StringComparison.OrdinalIgnoreCase))
        {
            // The grade the new version holds: the one in force when the version starts (the pages list today's grades).
            target = await GradeInForceAsync(code, start, ct);
            if (target is null)
                return MovementPayPlan.Refuse(MovementPayMessages.TargetGradeNotFound, effectiveDate);
        }

        var newBase = target is null ? profile.BaseSalary : MovementPayRules.NewBase(currentBase, target.BaseSalary);
        if (target is not null && await rules.CheckBoundsAsync(newBase, target.Id, ct) is { } outside)
            return MovementPayPlan.Refuse(outside, effectiveDate);

        // The applier's own check of a system change dated so (an active profile it does not start before): read-only.
        var probe = new PayProfileChangeRequest { EmployeeId = employeeId, Source = PayProfileChangeSource.Transfer, EffectiveFrom = start };
        if (await applier.CheckAsync(probe, ct) is { } refused)
            return MovementPayPlan.Refuse(refused.Error ?? PayProfileChangeMessages.NoActiveProfile, effectiveDate);

        var newPaid = target is null ? currentBase : newBase;
        var configuration = await repository.GetActiveConfigurationAsync(ct);
        Func<decimal, decimal> round = configuration is null
            ? v => decimal.Round(v, 2, MidpointRounding.AwayFromZero)
            : configuration.RoundMoney;
        var regime = string.IsNullOrWhiteSpace(regimeCode) ? null : regimeCode.Trim();

        // The pending stretch starts on the first day the employee was paid at all (a version in force or closed, never a placeholder):
        // no difference is owed for days before the employee's first version.
        var pendingFrom = effectiveDate;
        if (start > effectiveDate && newPaid != currentBase)
        {
            var firstPaid = await repository.EmployeePayProfiles.AsNoTracking()
                .Where(p => p.EmployeeId == employeeId && (p.IsActive || p.EffectiveTo != null))
                .MinAsync(p => (DateTime?)p.EffectiveFrom, ct);
            if (firstPaid is DateTime first && EmployeePayProfileVersioning.ToCalendarDate(first) > pendingFrom)
                pendingFrom = EmployeePayProfileVersioning.ToCalendarDate(first);
        }

        return new MovementPayPlan
        {
            ProfileId = profile.Id,
            EffectiveDate = effectiveDate,
            CurrentGradeId = profile.PayGradeId,
            CurrentGradeCode = profile.PayGrade?.GradeCode,
            CurrentBase = currentBase,
            StoredBase = profile.BaseSalary,
            NewGradeId = target?.Id ?? profile.PayGradeId,
            NewGradeCode = target?.GradeCode ?? profile.PayGrade?.GradeCode,
            NewBase = newPaid,
            CurrentOrgUnitId = profile.OrgUnitId,
            NewOrgUnitId = toOrgUnitId,
            CurrentRegimeCode = profile.RegimeCode,
            NewRegimeCode = regime,
            StartsFrom = start,
            SkipsSettledMonth = start != MovementPayRules.FirstCandidateStart(effectiveDate),
            Pending = MovementPayRules.PendingDifference(newPaid - currentBase, pendingFrom, start, round),
        };
    }

    /// <summary>
    /// The first month from <paramref name="from"/> to the current one that is settled for the employee (P-6's definition), or null: a
    /// compensation dated <paramref name="from"/> would rewrite what such a month paid.
    /// </summary>
    public async Task<DateOnly?> FirstSettledMonthFromAsync(Guid employeeId, DateOnly from, CancellationToken ct)
    {
        var last = MovementPayRules.FirstOfMonth(calendar.Today);
        for (var month = MovementPayRules.FirstOfMonth(from); month <= last; month = MovementPayRules.FirstOfNextMonth(month))
        {
            if (await rules.FindBlockingRunAsync(employeeId, month, ct) is not null)
                return month;
        }

        return null;
    }

    /// <summary>
    /// PLAN-74 (P-4): the employee's grade on <paramref name="asOf"/> as Payroll knows it. The grade is the active version's; «higher» is
    /// a scale value above that grade's in the scale in force on the date (a grade has no rank). The day he entered it is the start of the
    /// earliest version in the unbroken run of versions with that grade code (a transfer inside the grade makes a new version, the run goes
    /// on); it is reliable when that version was applied by a change request (a decision), not seeded or imported. Reads only.
    /// </summary>
    public async Task<MovementGradeStanding> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct)
    {
        // The versions that are service: in force, or closed (a placeholder is neither).
        var versions = await repository.EmployeePayProfiles.AsNoTracking()
            .Include(p => p.PayGrade)
            .Where(p => p.EmployeeId == employeeId && (p.IsActive || p.EffectiveTo != null))
            .OrderByDescending(p => p.EffectiveFrom)
            .ToListAsync(ct);
        var active = versions.FirstOrDefault(p => p.IsActive);
        if (active?.PayGrade is null)
            return MovementGradeStanding.Refuse(MovementPayMessages.NoGrade);
        var grade = await GradeInForceAsync(active.PayGrade.GradeCode, asOf, ct);
        if (grade is null)
            return MovementGradeStanding.Refuse(MovementPayMessages.GradeNotInForce);

        var start = active;
        foreach (var earlier in versions.SkipWhile(v => v.Id != active.Id).Skip(1))
        {
            if (!string.Equals(earlier.PayGrade?.GradeCode, active.PayGrade.GradeCode, StringComparison.OrdinalIgnoreCase))
                break;
            start = earlier;
        }

        var startId = start.Id;
        var reliable = await repository.PayProfileChangeRequests.AsNoTracking()
            .AnyAsync(r => r.AppliedProfileId == startId && r.State == PayProfileChangeState.Applied, ct);
        var higher = (await GradesInForceAsync(asOf, ct)).Where(g => g.BaseSalary > grade.BaseSalary).ToList();
        return new MovementGradeStanding(null, grade, EmployeePayProfileVersioning.ToCalendarDate(start.EffectiveFrom), reliable, higher);
    }

    /// <summary>The grade of that code in the active scale in force on the date (the latest scale first), as the contract's grade is found.</summary>
    public Task<PayGrade?> GradeInForceAsync(string gradeCode, DateOnly date, CancellationToken ct)
    {
        var day = EmployeePayProfileVersioning.ToStoredDate(date);
        var code = gradeCode.Trim();
        return repository.PayGrades.AsNoTracking()
            .Where(g => g.GradeCode == code
                        && g.SalaryScale != null
                        && g.SalaryScale.IsActive
                        && g.SalaryScale.EffectiveFrom <= day
                        && (g.SalaryScale.EffectiveTo == null || g.SalaryScale.EffectiveTo >= day))
            .OrderByDescending(g => g.SalaryScale!.EffectiveFrom)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The grades of the active scales in force on the date, for the transfer pages' list (code, name, scale value, bounds).</summary>
    public async Task<IReadOnlyList<PayGrade>> GradesInForceAsync(DateOnly date, CancellationToken ct)
    {
        var day = EmployeePayProfileVersioning.ToStoredDate(date);
        var grades = await repository.PayGrades.AsNoTracking()
            .Where(g => g.SalaryScale != null
                        && g.SalaryScale.IsActive
                        && g.SalaryScale.EffectiveFrom <= day
                        && (g.SalaryScale.EffectiveTo == null || g.SalaryScale.EffectiveTo >= day))
            .OrderByDescending(g => g.SalaryScale!.EffectiveFrom)
            .ToListAsync(ct);
        // One grade per code: the latest scale's.
        return grades.GroupBy(g => g.GradeCode, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderByDescending(g => g.BaseSalary).ThenBy(g => g.GradeCode, StringComparer.Ordinal).ToList();
    }
}
