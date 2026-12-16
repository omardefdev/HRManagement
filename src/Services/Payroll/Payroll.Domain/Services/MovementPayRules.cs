namespace Payroll.Domain.Services;

/// <summary>The difference owed and not paid for the days before a movement's version starts (D-MOV-8), and the stretch it covers.</summary>
public sealed record MovementPendingDifference(decimal Amount, DateOnly From, DateOnly To);

/// <summary>
/// PLAN-73 (P-5, P-6): the pure rules of a movement's pay effect, shared by the estimate the approver sees and by the party step that
/// applies it, so the number shown and the number applied are the same computation.
/// <list type="bullet">
/// <item><b>The base</b> (D-MOV-5): with a target grade that differs from the employee's, the new base is the larger of the current base
/// and the target grade's scale value — a transfer never lowers the base. Without a target grade, or with the same one, the base does not
/// change. The target grade's bounds are the applier's own rule (<c>PayProfileChangeRules.CheckBoundsAsync</c>).</item>
/// <item><b>The date</b> (P-6): a month's run reads one version of the profile for the whole month, so a version starts on a month's first
/// day — the decision's date when it is one, else the first day of the next month; a month settled for the employee is skipped.</item>
/// <item><b>The pending difference</b> (D-MOV-8): the monthly difference of the base for every whole month between the decision's date
/// and the version's start, and for a part of a month its days over the month's days, rounded as Payroll rounds money. Zero when the base
/// does not change. It is recorded, never paid here.</item>
/// </list>
/// </summary>
public static class MovementPayRules
{
    /// <summary>The new base with a target grade whose scale value is <paramref name="targetScaleValue"/>: never below the current one.</summary>
    public static decimal NewBase(decimal currentBase, decimal targetScaleValue) => Math.Max(currentBase, targetScaleValue);

    /// <summary>Whether a target grade changes the grade: named, and not the one the employee holds.</summary>
    public static bool ChangesGrade(Guid? currentGradeId, Guid? targetGradeId) => targetGradeId is Guid target && target != currentGradeId;

    public static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    public static DateOnly FirstOfNextMonth(DateOnly date) => FirstOfMonth(date).AddMonths(1);

    /// <summary>The first day a version for a decision dated <paramref name="effectiveDate"/> can hold, before settled months are skipped.</summary>
    public static DateOnly FirstCandidateStart(DateOnly effectiveDate) =>
        effectiveDate.Day == 1 ? effectiveDate : FirstOfNextMonth(effectiveDate);

    /// <summary>
    /// The pending difference for the days from <paramref name="effectiveDate"/> to the day before <paramref name="startsFrom"/>, or null
    /// when the version starts on the decision's date or the base does not change. Each month is rounded with <paramref name="round"/>
    /// (Payroll's <c>RoundMoney</c>), as the engine rounds a prorated base month by month.
    /// </summary>
    public static MovementPendingDifference? PendingDifference(
        decimal monthlyDifference, DateOnly effectiveDate, DateOnly startsFrom, Func<decimal, decimal> round)
    {
        ArgumentNullException.ThrowIfNull(round);
        if (startsFrom <= effectiveDate || monthlyDifference == 0m)
            return null;

        var last = startsFrom.AddDays(-1);
        decimal total = 0m;
        var cursor = effectiveDate;
        while (cursor <= last)
        {
            var monthStart = FirstOfMonth(cursor);
            var daysInMonth = DateTime.DaysInMonth(cursor.Year, cursor.Month);
            var monthEnd = monthStart.AddDays(daysInMonth - 1);
            var stretchEnd = monthEnd < last ? monthEnd : last;
            var days = stretchEnd.DayNumber - cursor.DayNumber + 1;
            total += days == daysInMonth ? monthlyDifference : round(monthlyDifference * days / daysInMonth);
            cursor = stretchEnd.AddDays(1);
        }

        return new MovementPendingDifference(total, effectiveDate, last);
    }
}
