using Payroll.Domain.Services.EndOfService;

namespace HRManagement.UnitTests;

/// <summary>PLAN-64 (§1): the years of service by the calendar (whole years by anniversary, then the days of that service year), never
/// by 365.25; the interruptions move the start.</summary>
public sealed class Sep064ServiceYearsTests
{
    private static decimal Years(string start, string effective, int gaps = 0) =>
        ServiceYearsCalculator.Years(DateOnly.Parse(start), DateOnly.Parse(effective), gaps);

    [Fact]
    public void Whole_years_by_anniversary()
    {
        // The effective date is the last day of service: 2016-03-01 .. 2026-02-28 is ten years exactly.
        Assert.Equal(10m, Years("2016-03-01", "2026-02-28"));
    }

    [Fact]
    public void The_plan_s_leaver_from_2006_is_about_twenty_point_two()
    {
        var years = Years("2006-03-01", "2026-05-20");
        Assert.Equal(20m + 81m / 365m, years);
        Assert.Equal(20.22m, decimal.Round(years, 2, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void A_leap_service_year_has_three_hundred_sixty_six_days()
    {
        // 2023-03-01 .. 2024-02-29: the service year 2023-03-01..2024-02-29 is 366 days long; one day short of a full year.
        Assert.Equal(365m / 366m, Years("2023-03-01", "2024-02-28"));
        Assert.Equal(1m, Years("2023-03-01", "2024-02-29"));
    }

    [Fact]
    public void A_start_on_the_twenty_ninth_of_february()
    {
        // Its anniversary in a common year is 28 February.
        Assert.Equal(1m, Years("2020-02-29", "2021-02-27"));
        Assert.Equal(4m, Years("2020-02-29", "2024-02-28"));
    }

    [Fact]
    public void An_effective_date_at_the_end_of_a_month()
    {
        Assert.Equal(5m + 30m / 365m, Years("2021-01-01", "2026-01-30"));
        Assert.Equal(5m + 31m / 365m, Years("2021-01-01", "2026-01-31"));
    }

    [Fact]
    public void Interruption_days_are_not_service()
    {
        Assert.Equal(Years("2010-03-01", "2026-05-20"), Years("2010-01-01", "2026-05-20", gaps: 59));
    }

    [Fact]
    public void An_effective_date_before_the_start_is_no_service()
    {
        Assert.Equal(0m, Years("2026-05-21", "2026-05-20"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Years("2020-01-01", "2026-01-01", gaps: -1));
    }
}
