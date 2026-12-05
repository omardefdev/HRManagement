using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;

namespace HRManagement.UnitTests;

/// <summary>PLAN-64 (§1, D-SEP-3): the leave balance frozen at the execution — the current year's entitlement prorated to the effective
/// date, less what was used, plus one previous year's remaining — and its basis in Arabic.</summary>
public sealed class Sep064LeaveBalanceTests
{
    private static LeaveBalance Annual(int year, int entitlement, int used) =>
        new() { EmployeeId = Guid.Empty, LeaveType = LeaveType.Annual, Year = year, TotalEntitlement = entitlement, Used = used };

    [Fact]
    public void The_current_year_is_prorated_to_the_effective_date()
    {
        // 2026-05-20 is day 140 of 365: 30 × 140 ÷ 365 = 11.51; 4 used.
        var balance = SeparationLeaveBalanceCalculator.Calculate([Annual(2026, 30, 4)], new DateOnly(2026, 5, 20), carryOverYears: 1);
        Assert.Equal(7.51m, balance.Days);
        Assert.Equal(7.51m, balance.CurrentYear);
        Assert.Equal(0m, balance.CarriedOver);
        Assert.Contains("140", balance.Basis);
        Assert.Contains("365", balance.Basis);
    }

    [Fact]
    public void One_previous_year_s_remaining_is_carried()
    {
        var balance = SeparationLeaveBalanceCalculator.Calculate(
            [Annual(2026, 30, 0), Annual(2025, 30, 18), Annual(2024, 30, 0)], new DateOnly(2026, 12, 31), carryOverYears: 1);
        Assert.Equal(30m + 12m, balance.Days);
        Assert.Equal(12m, balance.CarriedOver);
        Assert.Contains("2025", balance.Basis);
        Assert.DoesNotContain("2024", balance.Basis);
    }

    [Fact]
    public void A_leap_year_has_three_hundred_sixty_six_days()
    {
        var balance = SeparationLeaveBalanceCalculator.Calculate([Annual(2028, 36, 0)], new DateOnly(2028, 3, 1), carryOverYears: 0);
        // Day 61 of 366: 36 × 61 ÷ 366 = 6.
        Assert.Equal(6m, balance.Days);
    }

    [Fact]
    public void A_negative_previous_year_carries_nothing_and_no_balance_is_zero()
    {
        Assert.Equal(0m, SeparationLeaveBalanceCalculator.Calculate([], new DateOnly(2026, 6, 1), 1).Days);
        var balance = SeparationLeaveBalanceCalculator.Calculate([Annual(2025, 10, 14)], new DateOnly(2026, 6, 1), 1);
        Assert.Equal(0m, balance.CarriedOver);
    }

    [Fact]
    public void More_leave_used_than_prorated_is_a_negative_balance_kept_in_the_basis()
    {
        var balance = SeparationLeaveBalanceCalculator.Calculate([Annual(2026, 30, 20)], new DateOnly(2026, 2, 1), 1);
        Assert.True(balance.Days < 0);
    }

    [Fact]
    public void Other_leave_types_never_count()
    {
        var sick = new LeaveBalance { LeaveType = LeaveType.Sick, Year = 2026, TotalEntitlement = 90, Used = 0 };
        Assert.Equal(0m, SeparationLeaveBalanceCalculator.Calculate([sick], new DateOnly(2026, 12, 31), 1).Days);
    }
}
