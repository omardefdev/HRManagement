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
    public void A_whole_year_balance_keeps_the_same_number_and_the_same_words()
    {
        // PLAN-71 (P-6): every balance made before the ledger has no start date: the formula and its basis are PLAN-64's, unchanged.
        var balance = SeparationLeaveBalanceCalculator.Calculate([Annual(2026, 30, 4), Annual(2025, 30, 18)], new DateOnly(2026, 5, 20), carryOverYears: 1);
        Assert.Equal(7.51m + 12m, balance.Days);
        Assert.Equal("رصيد 2026: 30 × 140 ÷ 365 − 4 مستخدم = 7.51؛ المتبقي من 2025: 12؛ المجموع 19.51 يوماً حتى 2026-05-20", balance.Basis);
    }

    [Fact]
    public void A_first_year_balance_is_earned_from_its_service_start_not_from_the_first_of_january()
    {
        // PLAN-71 (P-6): hired on 2026-07-01, the accrual gave 30 × 184 ÷ 365 = 15 (floor). At 2026-09-30 he served 92 of its 184 days:
        // 15 × 92 ÷ 184 = 7.5, less 2 used. The older formula would have cut it twice (15 × 273 ÷ 365 = 11.22 from 1 January).
        var start = new DateOnly(2026, 7, 1);
        var entitlement = HR.Contracts.Domain.Services.LeaveEntitlementRules.Entitlement(30, 2026, start, HR.Contracts.Domain.Services.LeaveAccrualRounding.Floor);
        Assert.Equal(15, entitlement);
        var first = Annual(2026, entitlement, 2);
        first.EntitlementFrom = start;
        var balance = SeparationLeaveBalanceCalculator.Calculate([first], new DateOnly(2026, 9, 30), carryOverYears: 1);
        Assert.Equal(5.5m, balance.Days);
        Assert.Equal("رصيد 2026 (يُحتسب من 2026-07-01): 15 × 92 ÷ 184 − 2 مستخدم = 5.5؛ لا رصيد مرحّل (حتى 1 سنة سابقة)؛ المجموع 5.5 يوماً حتى 2026-09-30", balance.Basis);
    }

    [Theory]
    [InlineData(2026, 3, 15)]
    [InlineData(2026, 7, 1)]
    [InlineData(2026, 12, 31)]
    [InlineData(2028, 2, 29)]
    public void On_the_last_day_of_the_year_a_first_year_settlement_earns_exactly_what_the_accrual_gave(int year, int month, int day)
    {
        var start = new DateOnly(year, month, day);
        foreach (var rounding in new[] { HR.Contracts.Domain.Services.LeaveAccrualRounding.Floor, HR.Contracts.Domain.Services.LeaveAccrualRounding.HalfUp })
        {
            var entitlement = HR.Contracts.Domain.Services.LeaveEntitlementRules.Entitlement(30, year, start, rounding);
            var balance = Annual(year, entitlement, 0);
            balance.EntitlementFrom = HR.Contracts.Domain.Services.LeaveEntitlementRules.EntitlementFrom(year, start);
            Assert.Equal(entitlement, SeparationLeaveBalanceCalculator.Calculate([balance], new DateOnly(year, 12, 31), 0).Days);
        }
    }

    [Fact]
    public void An_effective_date_before_the_service_start_earns_nothing_of_that_year()
    {
        var first = Annual(2026, 15, 0);
        first.EntitlementFrom = new DateOnly(2026, 7, 1);
        Assert.Equal(0m, SeparationLeaveBalanceCalculator.Calculate([first], new DateOnly(2026, 6, 30), 0).Days);
    }

    [Fact]
    public void Other_leave_types_never_count()
    {
        var sick = new LeaveBalance { LeaveType = LeaveType.Sick, Year = 2026, TotalEntitlement = 90, Used = 0 };
        Assert.Equal(0m, SeparationLeaveBalanceCalculator.Calculate([sick], new DateOnly(2026, 12, 31), 1).Days);
    }
}
