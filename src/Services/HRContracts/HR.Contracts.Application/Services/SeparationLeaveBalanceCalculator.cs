using System.Globalization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>PLAN-64 (D-SEP-3): the settlement's leave options (<c>Separation:Settlement</c>).</summary>
public sealed class SeparationSettlementOptions
{
    public const string SectionName = "Separation:Settlement";

    /// <summary>How many previous years' remaining annual leave joins the current year's prorated balance (the owner's default: 1).</summary>
    public int LeaveCarryOverYears { get; set; } = 1;
}

/// <summary>The leave balance a settlement pays (days, two decimals) and its basis, written in Arabic.</summary>
public sealed record SeparationLeaveBalance(decimal Days, string Basis, decimal CurrentYear, decimal CarriedOver);

/// <summary>
/// PLAN-64 (§1, D-SEP-3): the leave balance at the separation's execution, frozen on the record — the current year's annual entitlement
/// prorated to the effective date (<c>TotalEntitlement × elapsed days ÷ the year's days − Used</c>) plus the remaining annual leave of up
/// to <see cref="SeparationSettlementOptions.LeaveCarryOverYears"/> previous years (a negative remaining carries nothing). It replaces the
/// effective year's remaining days alone.
/// </summary>
public static class SeparationLeaveBalanceCalculator
{
    public static SeparationLeaveBalance Calculate(IEnumerable<LeaveBalance> annualBalances, DateOnly effectiveDate, int carryOverYears)
    {
        var balances = annualBalances.Where(b => b.LeaveType == LeaveType.Annual).ToList();
        var year = effectiveDate.Year;
        var daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;
        var elapsed = effectiveDate.DayOfYear;
        var current = balances.Where(b => b.Year == year).ToList();
        var entitlement = current.Sum(b => b.TotalEntitlement);
        var used = current.Sum(b => b.Used);
        var prorated = decimal.Round((decimal)entitlement * elapsed / daysInYear, 2, MidpointRounding.AwayFromZero) - used;

        var carried = 0m;
        var carriedParts = new List<string>();
        for (var back = 1; back <= Math.Max(0, carryOverYears); back++)
        {
            var previous = balances.Where(b => b.Year == year - back).ToList();
            if (previous.Count == 0)
                continue;
            var remaining = Math.Max(0, previous.Sum(b => b.Remaining));
            carried += remaining;
            carriedParts.Add(string.Create(CultureInfo.InvariantCulture, $"المتبقي من {year - back}: {remaining}"));
        }

        var total = prorated + carried;
        var basis = string.Create(CultureInfo.InvariantCulture,
            $"رصيد {year}: {entitlement} × {elapsed} ÷ {daysInYear} − {used} مستخدم = {prorated:0.##}؛ ") +
            (carriedParts.Count == 0
                ? string.Create(CultureInfo.InvariantCulture, $"لا رصيد مرحّل (حتى {Math.Max(0, carryOverYears)} سنة سابقة)")
                : string.Join("، ", carriedParts)) +
            string.Create(CultureInfo.InvariantCulture, $"؛ المجموع {total:0.##} يوماً حتى {effectiveDate:yyyy-MM-dd}");
        return new SeparationLeaveBalance(total, basis, prorated, carried);
    }

    public static async Task<SeparationLeaveBalance> LoadAsync(
        IContractsRepository repository, Guid employeeId, DateOnly effectiveDate, int carryOverYears, CancellationToken ct)
    {
        var from = effectiveDate.Year - Math.Max(0, carryOverYears);
        var balances = await repository.LeaveBalances
            .AsNoTracking()
            .Where(b => b.EmployeeId == employeeId && b.LeaveType == LeaveType.Annual && b.Year >= from && b.Year <= effectiveDate.Year)
            .ToListAsync(ct);
        return Calculate(balances, effectiveDate, carryOverYears);
    }
}
