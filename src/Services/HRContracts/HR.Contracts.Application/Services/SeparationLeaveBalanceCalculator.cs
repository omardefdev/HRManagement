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
/// <para>
/// PLAN-71 (P-6): the two prorations agree. A balance whose entitlement the accrual already cut to a service start inside the year
/// (<c>LeaveBalance.EntitlementFrom</c>) is earned from that date: <c>TotalEntitlement × the days from the start to the effective date ÷ the
/// days from the start to 31 December − Used</c>. A whole-year balance (every balance before PLAN-71: no start date) is the formula above,
/// the same number and the same words, so no existing settlement result moves.
/// </para>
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
        var from = current.Select(b => b.EntitlementFrom).FirstOrDefault(d => d is DateOnly f && f.Year == year && f > new DateOnly(year, 1, 1));
        decimal prorated;
        string currentBasis;
        if (from is DateOnly start)
        {
            // PLAN-71 (P-6): the entitlement counts from the service start; earned from it to the effective date.
            var span = new DateOnly(year, 12, 31).DayNumber - start.DayNumber + 1;
            var served = effectiveDate >= start ? effectiveDate.DayNumber - start.DayNumber + 1 : 0;
            prorated = decimal.Round((decimal)entitlement * served / span, 2, MidpointRounding.AwayFromZero) - used;
            currentBasis = string.Create(CultureInfo.InvariantCulture,
                $"رصيد {year} (يُحتسب من {start:yyyy-MM-dd}): {entitlement} × {served} ÷ {span} − {used} مستخدم = {prorated:0.##}؛ ");
        }
        else
        {
            prorated = decimal.Round((decimal)entitlement * elapsed / daysInYear, 2, MidpointRounding.AwayFromZero) - used;
            currentBasis = string.Create(CultureInfo.InvariantCulture,
                $"رصيد {year}: {entitlement} × {elapsed} ÷ {daysInYear} − {used} مستخدم = {prorated:0.##}؛ ");
        }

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
        var basis = currentBasis +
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
