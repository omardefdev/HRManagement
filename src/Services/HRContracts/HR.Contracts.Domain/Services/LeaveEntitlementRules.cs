namespace HR.Contracts.Domain.Services;

/// <summary>PLAN-71 (D-71-2): how the proportional entitlement is rounded (<c>Leave:Accrual:Rounding</c>).</summary>
public enum LeaveAccrualRounding
{
    /// <summary>Down to a whole day (the owner's default).</summary>
    Floor,

    /// <summary>To the nearest whole day, a half going up.</summary>
    HalfUp
}

/// <summary>
/// PLAN-71 (§2, P-5, D-LVA-6, D-LVA-1): the one rule for a year's entitlement of a type that uses a balance. The yearly value is the
/// agency's policy's <c>MaxDaysPerYear</c> (provisional until the legal catalog, LVA-D) — never a number in code. For a service start
/// date:
/// <list type="bullet">
/// <item>before the year: the whole yearly value;</item>
/// <item>inside the year: the yearly value × the days from the start date to 31 December, both included, ÷ the year's days (365 or 366),
/// rounded by <see cref="LeaveAccrualRounding"/>;</item>
/// <item>after the year: nothing (the employee was not in service in it).</item>
/// </list>
/// Examples for 30 days a year: 1 January 2027 → 30; 1 July 2027 → 30 × 184 ÷ 365 = 15.12 → 15; 31 December 2027 → 0.08 → 0 (Floor) or
/// 0 (HalfUp); 1 July 2028 (a leap year) → 30 × 184 ÷ 366 = 15.08 → 15.
/// </summary>
public static class LeaveEntitlementRules
{
    public static int DaysInYear(int year) => DateTime.IsLeapYear(year) ? 366 : 365;

    /// <summary>Whether the employee was in service at some point of <paramref name="year"/> (the start date is not after it).</summary>
    public static bool InServiceDuring(int year, DateOnly serviceStart) => serviceStart.Year <= year;

    /// <summary>The days of <paramref name="year"/> the entitlement counts: from the start (or 1 January) to 31 December, both included.</summary>
    public static int CountedDays(int year, DateOnly serviceStart)
    {
        if (serviceStart.Year > year)
            return 0;
        var from = serviceStart.Year < year ? new DateOnly(year, 1, 1) : serviceStart;
        return new DateOnly(year, 12, 31).DayNumber - from.DayNumber + 1;
    }

    /// <summary>The entitlement of <paramref name="year"/> for <paramref name="maxDaysPerYear"/> and a service start date.</summary>
    public static int Entitlement(int maxDaysPerYear, int year, DateOnly serviceStart, LeaveAccrualRounding rounding)
    {
        if (maxDaysPerYear <= 0 || serviceStart.Year > year)
            return 0;
        if (serviceStart.Year < year)
            return maxDaysPerYear;

        var exact = (decimal)maxDaysPerYear * CountedDays(year, serviceStart) / DaysInYear(year);
        var rounded = rounding == LeaveAccrualRounding.HalfUp
            ? decimal.Round(exact, 0, MidpointRounding.AwayFromZero)
            : decimal.Floor(exact);
        return (int)Math.Min(maxDaysPerYear, rounded);
    }

    /// <summary>The date the entitlement counts from when it is cut inside the year (the start date); empty for a whole year.</summary>
    public static DateOnly? EntitlementFrom(int year, DateOnly serviceStart) =>
        serviceStart.Year == year && serviceStart != new DateOnly(year, 1, 1) ? serviceStart : null;
}
