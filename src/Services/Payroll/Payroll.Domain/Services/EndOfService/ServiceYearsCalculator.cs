namespace Payroll.Domain.Services.EndOfService;

/// <summary>
/// PLAN-64 (§1): the years of service by the calendar — never a division by 365.25. The service runs from its start (inclusive) to the
/// effective date (the last day of service, inclusive), less the interruption days (which move the start forward). Whole years count by
/// anniversary; the days after the last anniversary are a fraction of that service year's own length (365 or 366 days). A start on
/// 29 February has its anniversary on 28 February in a common year (<see cref="DateOnly.AddYears"/>). Unrounded: the calculator rounds by
/// the version's rounding.
/// </summary>
public static class ServiceYearsCalculator
{
    public static decimal Years(DateOnly start, DateOnly effectiveDate, int interruptionDays = 0)
    {
        if (interruptionDays < 0)
            throw new ArgumentOutOfRangeException(nameof(interruptionDays), interruptionDays, "Interruption days cannot be negative.");

        var from = start.AddDays(interruptionDays);
        var end = effectiveDate.AddDays(1);
        if (end <= from)
            return 0m;

        var whole = end.Year - from.Year;
        var anniversary = from.AddYears(whole);
        if (anniversary > end)
        {
            whole--;
            anniversary = from.AddYears(whole);
        }

        var next = from.AddYears(whole + 1);
        var remainder = end.DayNumber - anniversary.DayNumber;
        var yearLength = next.DayNumber - anniversary.DayNumber;
        return whole + (decimal)remainder / yearLength;
    }
}
