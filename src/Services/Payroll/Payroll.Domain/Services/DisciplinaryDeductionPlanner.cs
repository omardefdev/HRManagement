namespace Payroll.Domain.Services;

/// <summary>The kind of a disciplinary row: a monthly installment of a deduction penalty, or a suspension's unpaid days of one month.</summary>
public enum DisciplinaryRowKind
{
    Installment = 0,
    SuspensionDays = 1
}

/// <summary>
/// One planned disciplinary row. <see cref="DueMonth"/> is the first day of the month a run takes it in; <see cref="SourceMonth"/> is the
/// suspension's own month (the installment's due month for an installment); <see cref="Days"/> the suspension's days priced in it.
/// </summary>
public sealed record PlannedDisciplinaryRow(DisciplinaryRowKind Kind, DateOnly DueMonth, DateOnly SourceMonth, int Number, decimal Amount, int Days = 0);

/// <summary>A plan: its rows, and the notes of what it could not write (a month with no room under the cap).</summary>
public sealed record DisciplinaryDeductionPlan(IReadOnlyList<PlannedDisciplinaryRow> Rows, IReadOnlyList<string> Notes)
{
    public decimal Total => Rows.Sum(r => r.Amount);
}

/// <summary>A row a revision found: its kind, its number (installments) or month (suspension), its amount, and whether a run applied it.</summary>
public sealed record ExistingDisciplinaryRow(DisciplinaryRowKind Kind, int Number, DateOnly SourceMonth, decimal Amount, bool Applied);

/// <summary>What an appeal changes: the positive amount returned, and the rows the standing effect still asks for (all unapplied rows go).</summary>
public sealed record DisciplinaryRevision(decimal Refund, IReadOnlyList<PlannedDisciplinaryRow> Remaining, IReadOnlyList<string> Notes);

/// <summary>
/// PLAN-76 (P-7, P-10, D-76-2, D-76-3, D-76-4): Payroll's disciplinary rows, pure. Every amount is priced once, from the base on the effect's day,
/// and rounded once by the configuration's rule (<paramref name="round"/>).
/// <list type="bullet">
/// <item><b>Installments:</b> one a month for the penalty's months, each the percent of the base; in one month the employee's disciplinary
/// installments of all his decisions never exceed the cap's percent of the base — an installment is cut to the room left, and with no room
/// it is not written (a note says so); nothing moves to a later month.</item>
/// <item><b>A suspension's unpaid days:</b> for each calendar month it touches, its days in that month × the day's wage × (100 − the pay kept)
/// ÷ 100. The day's wage is the configuration's, as an absent day is priced: on the 30-day basis the base ÷ the divisor and calendar days;
/// otherwise the base ÷ the month's working days, and the suspension's working days in it. Not under the cap. A day another of the
/// employee's suspensions already prices (<c>excluded</c>) is not priced again: overlapping suspensions cost one day's wage a day.</item>
/// <item><b>The month:</b> a row is due in its own month; when a regular run of that month is already calculated, in the first later month
/// that has none. One decision's installments stay one a month, in order.</item>
/// </list>
/// </summary>
public static class DisciplinaryDeductionPlanner
{
    public static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    public static DateOnly LastDayOf(DateOnly month) => month.AddMonths(1).AddDays(-1);

    /// <summary>The first month from <paramref name="month"/> on that has no calculated regular run.</summary>
    public static DateOnly FirstOpenMonth(DateOnly month, Func<DateOnly, bool> calculated)
    {
        var m = MonthOf(month);
        for (var guard = 0; guard < 240 && calculated(m); guard++)
            m = m.AddMonths(1);
        return m;
    }

    /// <summary>The cap's amount in a month: the percent of the base, rounded once.</summary>
    public static decimal CapAmount(decimal baseSalary, decimal capPercent, Func<decimal, decimal> round) =>
        round(baseSalary * capPercent / 100m);

    public static DisciplinaryDeductionPlan Installments(
        decimal baseSalary,
        decimal percent,
        int months,
        decimal capPercent,
        DateOnly firstMonth,
        Func<DateOnly, bool> calculated,
        Func<DateOnly, decimal> alreadyInMonth,
        Func<decimal, decimal> round,
        int firstNumber = 1)
    {
        var rows = new List<PlannedDisciplinaryRow>();
        var notes = new List<string>();
        if (baseSalary <= 0 || percent <= 0 || months <= 0)
            return new DisciplinaryDeductionPlan(rows, notes);

        var installment = round(baseSalary * percent / 100m);
        return Place(Enumerable.Repeat(installment, months).ToList(), baseSalary, capPercent, firstMonth, calculated, alreadyInMonth, round, firstNumber, rows, notes);
    }

    /// <summary>Installments of the given amounts, one a month from the first open month, each cut to the cap's room.</summary>
    private static DisciplinaryDeductionPlan Place(
        IReadOnlyList<decimal> amounts,
        decimal baseSalary,
        decimal capPercent,
        DateOnly firstMonth,
        Func<DateOnly, bool> calculated,
        Func<DateOnly, decimal> alreadyInMonth,
        Func<decimal, decimal> round,
        int firstNumber,
        List<PlannedDisciplinaryRow> rows,
        List<string> notes)
    {
        var cap = CapAmount(baseSalary, capPercent, round);
        var month = FirstOpenMonth(firstMonth, calculated);
        for (var i = 0; i < amounts.Count; i++)
        {
            if (i > 0)
                month = FirstOpenMonth(month.AddMonths(1), calculated);
            var number = firstNumber + i;
            var room = cap - alreadyInMonth(month);
            var amount = Math.Min(amounts[i], room);
            if (amount <= 0)
            {
                notes.Add($"القسط {number}: لا متسع تحت سقف الحسم الشهري في {month:yyyy-MM}؛ لم يُكتب");
                continue;
            }

            if (amount < amounts[i])
                notes.Add($"القسط {number}: خُفّض إلى المتسع تحت سقف الحسم الشهري في {month:yyyy-MM}");
            rows.Add(new PlannedDisciplinaryRow(DisciplinaryRowKind.Installment, month, month, number, amount));
        }

        return new DisciplinaryDeductionPlan(rows, notes);
    }

    /// <param name="workingDays">The working days in [first, last] by the configuration and the holidays (<c>PayrollPeriodRules.CountWorkingDays</c>).</param>
    public static DisciplinaryDeductionPlan Suspension(
        decimal baseSalary,
        DateOnly start,
        int days,
        decimal payKeptPercent,
        bool calendar30,
        int dailyRateDivisor,
        Func<DateOnly, DateOnly, int> workingDays,
        Func<DateOnly, bool> calculated,
        Func<decimal, decimal> round,
        DateOnly? earliestDue = null,
        Func<DateOnly, bool>? excluded = null)
    {
        var rows = new List<PlannedDisciplinaryRow>();
        if (baseSalary <= 0 || days <= 0 || payKeptPercent >= 100)
            return new DisciplinaryDeductionPlan(rows, []);

        var end = start.AddDays(days - 1);
        var unpaid = (100m - Math.Max(0m, payKeptPercent)) / 100m;
        var number = 0;
        for (var month = MonthOf(start); month <= end; month = month.AddMonths(1))
        {
            var from = start > month ? start : month;
            var last = LastDayOf(month);
            var to = end < last ? end : last;
            int priced;
            decimal wage;
            if (calendar30)
            {
                priced = Segments(from, to, excluded).Sum(seg => seg.To.DayNumber - seg.From.DayNumber + 1);
                wage = dailyRateDivisor > 0 ? baseSalary / dailyRateDivisor : 0m;
            }
            else
            {
                priced = Segments(from, to, excluded).Sum(seg => workingDays(seg.From, seg.To));
                var inMonth = workingDays(month, last);
                wage = inMonth > 0 ? baseSalary / inMonth : 0m;
            }

            number++;
            var amount = round(wage * priced * unpaid);
            if (amount <= 0)
                continue;
            var due = FirstOpenMonth(earliestDue is DateOnly e && e > month ? e : month, calculated);
            rows.Add(new PlannedDisciplinaryRow(DisciplinaryRowKind.SuspensionDays, due, month, number, amount, priced));
        }

        return new DisciplinaryDeductionPlan(rows, []);
    }

    /// <summary>The runs of consecutive days of [<paramref name="from"/>, <paramref name="to"/>] that <paramref name="excluded"/> leaves.</summary>
    private static IEnumerable<(DateOnly From, DateOnly To)> Segments(DateOnly from, DateOnly to, Func<DateOnly, bool>? excluded)
    {
        if (excluded is null)
        {
            yield return (from, to);
            yield break;
        }

        DateOnly? start = null;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (excluded(day))
            {
                if (start is DateOnly open)
                    yield return (open, day.AddDays(-1));
                start = null;
            }
            else
            {
                start ??= day;
            }
        }

        if (start is DateOnly last)
            yield return (last, to);
    }

    /// <summary>
    /// The review of PLAN-76: an appeal never makes a penalty heavier, so the standing effect of one kind never asks more than the original of
    /// that kind asked (<paramref name="maxTotal"/>; zero when the original had none — a suspension an appeal adds is not priced). The rows are
    /// kept in order and the last one cut to what is left.
    /// </summary>
    public static DisciplinaryDeductionPlan TrimTo(DisciplinaryDeductionPlan plan, decimal maxTotal)
    {
        var rows = new List<PlannedDisciplinaryRow>();
        var left = Math.Max(0m, maxTotal);
        foreach (var row in plan.Rows)
        {
            if (left <= 0)
                break;
            var amount = Math.Min(row.Amount, left);
            rows.Add(amount == row.Amount ? row : row with { Amount = amount });
            left -= amount;
        }

        return new DisciplinaryDeductionPlan(rows, plan.Notes);
    }

    /// <summary>
    /// D-76-4, P-10: bring what exists to the standing effect (none for «revoked»). Per kind, what runs applied beyond the standing total is
    /// returned by one positive amount; the standing effect's amounts not yet covered by what was applied are asked again — installments one a
    /// month from the first open month under the cap, a suspension's month in its own month or the first open one; every unapplied row goes.
    /// The standing effect's periods count from the first effect's day.
    /// </summary>
    public static DisciplinaryRevision Revise(
        IReadOnlyList<ExistingDisciplinaryRow> existing,
        DisciplinaryDeductionPlan standingInstallments,
        DisciplinaryDeductionPlan standingSuspension,
        decimal baseSalary,
        decimal capPercent,
        DateOnly firstOpenMonth,
        Func<DateOnly, bool> calculated,
        Func<DateOnly, decimal> alreadyInMonth,
        Func<decimal, decimal> round)
    {
        var notes = new List<string>();
        var remaining = new List<PlannedDisciplinaryRow>();
        var refund = 0m;

        // Installments: what was applied against the standing installments in order.
        var appliedInstallments = existing.Where(r => r.Kind == DisciplinaryRowKind.Installment && r.Applied).ToList();
        var applied = appliedInstallments.Sum(r => r.Amount);
        var standing = standingInstallments.Rows.Select(r => r.Amount).ToList();
        refund += Math.Max(0m, applied - standing.Sum());
        var stillAsked = Uncovered(standing, applied);
        if (stillAsked.Count > 0)
        {
            var nextNumber = appliedInstallments.Count == 0 ? 1 : appliedInstallments.Max(r => r.Number) + 1;
            var placed = Place(stillAsked, baseSalary, capPercent, firstOpenMonth, calculated, alreadyInMonth, round, nextNumber, [], notes);
            remaining.AddRange(placed.Rows);
        }

        // A suspension's unpaid days: month by month, what was applied against the standing month.
        var appliedDays = existing.Where(r => r.Kind == DisciplinaryRowKind.SuspensionDays && r.Applied).ToList();
        var appliedTotal = appliedDays.Sum(r => r.Amount);
        refund += Math.Max(0m, appliedTotal - standingSuspension.Total);
        var covered = appliedTotal;
        foreach (var row in standingSuspension.Rows.OrderBy(r => r.SourceMonth))
        {
            if (covered >= row.Amount)
            {
                covered -= row.Amount;
                continue;
            }

            var left = row.Amount - covered;
            covered = 0m;
            var due = FirstOpenMonth(row.SourceMonth > firstOpenMonth ? row.SourceMonth : firstOpenMonth, calculated);
            remaining.Add(row with { DueMonth = due, Amount = left });
        }

        return new DisciplinaryRevision(refund, remaining, notes);
    }

    /// <summary>The standing amounts left once <paramref name="applied"/> has covered them in order.</summary>
    private static List<decimal> Uncovered(IReadOnlyList<decimal> standing, decimal applied)
    {
        var left = new List<decimal>();
        var covered = applied;
        foreach (var amount in standing)
        {
            if (covered >= amount)
            {
                covered -= amount;
                continue;
            }

            left.Add(amount - covered);
            covered = 0m;
        }

        return left;
    }
}
