using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (P-5, D-71-2): the entitlement's one rule — the whole yearly value for a service that started before the year; the value × the
/// days from the start to 31 December (both included) ÷ the year's days, rounded by the setting, for a start inside it; nothing for a start
/// after it. Worked dates, both roundings, a leap year. And the leave year's clock: Damascus's calendar day, and the opening window.
/// </summary>
public sealed class Lva071ProrationTests
{
    [Theory]
    // A start before the year: the whole value.
    [InlineData(30, 2027, "2015-05-11", LeaveAccrualRounding.Floor, 30)]
    [InlineData(30, 2027, "2026-12-31", LeaveAccrualRounding.Floor, 30)]
    // 1 January: the whole value (365 of 365 days).
    [InlineData(30, 2027, "2027-01-01", LeaveAccrualRounding.Floor, 30)]
    [InlineData(30, 2027, "2027-01-01", LeaveAccrualRounding.HalfUp, 30)]
    // 1 July: 184 of 365 days — 30 × 184 ÷ 365 = 15.12, half the value.
    [InlineData(30, 2027, "2027-07-01", LeaveAccrualRounding.Floor, 15)]
    [InlineData(30, 2027, "2027-07-01", LeaveAccrualRounding.HalfUp, 15)]
    // 1 October: 92 days — 30 × 92 ÷ 365 = 7.56: down to 7, or up to 8.
    [InlineData(30, 2027, "2027-10-01", LeaveAccrualRounding.Floor, 7)]
    [InlineData(30, 2027, "2027-10-01", LeaveAccrualRounding.HalfUp, 8)]
    // 31 December: one day — 0.08.
    [InlineData(30, 2027, "2027-12-31", LeaveAccrualRounding.Floor, 0)]
    [InlineData(30, 2027, "2027-12-31", LeaveAccrualRounding.HalfUp, 0)]
    // A leap year: 1 July 2028 counts 184 of 366 days — 15.08; 1 March 2028, 306 of 366 — 25.08.
    [InlineData(30, 2028, "2028-07-01", LeaveAccrualRounding.Floor, 15)]
    [InlineData(30, 2028, "2028-03-01", LeaveAccrualRounding.HalfUp, 25)]
    [InlineData(30, 2028, "2028-02-29", LeaveAccrualRounding.Floor, 25)]
    // A start after the year: nothing.
    [InlineData(30, 2027, "2028-01-01", LeaveAccrualRounding.Floor, 0)]
    // Another policy value: 21 days, 1 July 2027 — 21 × 184 ÷ 365 = 10.59.
    [InlineData(21, 2027, "2027-07-01", LeaveAccrualRounding.Floor, 10)]
    [InlineData(21, 2027, "2027-07-01", LeaveAccrualRounding.HalfUp, 11)]
    public void The_entitlement_follows_the_service_start(int maxDays, int year, string start, LeaveAccrualRounding rounding, int expected)
    {
        var serviceStart = DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, LeaveEntitlementRules.Entitlement(maxDays, year, serviceStart, rounding));
    }

    [Fact]
    public void The_counted_days_and_the_date_the_entitlement_counts_from()
    {
        Assert.Equal(184, LeaveEntitlementRules.CountedDays(2027, new DateOnly(2027, 7, 1)));
        Assert.Equal(365, LeaveEntitlementRules.CountedDays(2027, new DateOnly(2020, 7, 1)));
        Assert.Equal(366, LeaveEntitlementRules.CountedDays(2028, new DateOnly(2028, 1, 1)));
        Assert.Equal(0, LeaveEntitlementRules.CountedDays(2027, new DateOnly(2028, 1, 1)));
        Assert.Equal(new DateOnly(2027, 7, 1), LeaveEntitlementRules.EntitlementFrom(2027, new DateOnly(2027, 7, 1)));
        Assert.Null(LeaveEntitlementRules.EntitlementFrom(2027, new DateOnly(2027, 1, 1)));
        Assert.Null(LeaveEntitlementRules.EntitlementFrom(2027, new DateOnly(2010, 3, 5)));
        Assert.False(LeaveEntitlementRules.InServiceDuring(2027, new DateOnly(2028, 1, 1)));
    }

    [Fact]
    public void A_policy_without_days_gives_nothing_and_the_value_is_never_passed()
    {
        Assert.Equal(0, LeaveEntitlementRules.Entitlement(0, 2027, new DateOnly(2020, 1, 1), LeaveAccrualRounding.HalfUp));
        foreach (var day in Enumerable.Range(0, 366).Select(d => new DateOnly(2028, 1, 1).AddDays(d)))
            Assert.InRange(LeaveEntitlementRules.Entitlement(30, 2028, day, LeaveAccrualRounding.HalfUp), 0, 30);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void The_leave_year_is_the_calendar_year_in_Damascus()
    {
        // 31 December 2026 at 21:30 UTC is 1 January 2027, 00:30, in Damascus (UTC+3).
        Assert.Equal(new DateOnly(2027, 1, 1), LeaveYearClock.Today(new FixedTime(new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero))));
        Assert.Equal(new DateOnly(2026, 12, 31), LeaveYearClock.Today(new FixedTime(new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero))));
    }

    [Fact]
    public void The_next_year_opens_a_set_number_of_days_before_it_starts()
    {
        Assert.Equal([2026], LeaveYearClock.OpenYears(new DateOnly(2026, 11, 30), 31));
        Assert.Equal([2026, 2027], LeaveYearClock.OpenYears(new DateOnly(2026, 12, 1), 31));
        Assert.Equal([2026, 2027], LeaveYearClock.OpenYears(new DateOnly(2026, 12, 31), 31));
        Assert.Equal([2027], LeaveYearClock.OpenYears(new DateOnly(2027, 1, 1), 31));
        Assert.Equal([2026], LeaveYearClock.OpenYears(new DateOnly(2026, 12, 31), 0));
    }
}
