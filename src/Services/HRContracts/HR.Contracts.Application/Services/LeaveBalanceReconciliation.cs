using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Enums;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>A balance whose numbers differ from the sums of its ledger lines.</summary>
public sealed record LeaveBalanceDifference(
    Guid BalanceId,
    Guid EmployeeId,
    LeaveType LeaveType,
    int Year,
    int TotalEntitlement,
    int Used,
    int EntitlementLines,
    int UsedLines);

/// <summary>
/// PLAN-71 (§1, P-4): the balances of the caller's agency whose <c>TotalEntitlement</c> or <c>Used</c> is not the sum of their lines. It
/// shows them — the daily job counts them (a log line, the gauge <c>leave_balance_ledger_differences</c>), the page lists them — and
/// corrects nothing: a difference is explained by people (an adjustment, a repair).
/// </summary>
public static class LeaveBalanceReconciliation
{
    public const string DifferencesGaugeName = "leave_balance_ledger_differences";

    private static readonly ConcurrentDictionary<Guid, int> LastCountByTenant = new();

    private static readonly Meter Meter = new(SagaMetrics.MeterName);

    private static readonly ObservableGauge<int> Gauge = Meter.CreateObservableGauge(
        DifferencesGaugeName,
        () => LastCountByTenant.Select(p => new Measurement<int>(p.Value, new KeyValuePair<string, object?>("tenant", p.Key.ToString("D")))),
        description: "PLAN-71: leave balances whose numbers differ from their ledger lines, by agency, at the reconciliation's last run.");

    /// <summary>
    /// The balances of the agency in the session whose numbers differ from their lines, by employee, type and year;
    /// <paramref name="onlyEmployees"/> (a restricted caller's employees) filters before the projection, where the database can.
    /// </summary>
    public static IQueryable<LeaveBalanceDifference> Differences(IContractsRepository repository, IQueryable<Guid>? onlyEmployees = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var entries = repository.LeaveBalanceEntries;
        var balances = repository.LeaveBalances.AsNoTracking();
        if (onlyEmployees is not null)
            balances = balances.Where(b => onlyEmployees.Contains(b.EmployeeId));
        return from b in balances
               let entitlementLines = entries.Where(e => e.LeaveBalanceId == b.Id && e.Side == LeaveBalanceSide.Entitlement).Sum(e => (int?)e.Days) ?? 0
               let usedLines = entries.Where(e => e.LeaveBalanceId == b.Id && e.Side == LeaveBalanceSide.Used).Sum(e => (int?)e.Days) ?? 0
               where entitlementLines != b.TotalEntitlement || usedLines != b.Used
               orderby b.Year descending, b.EmployeeId, b.LeaveType
               select new LeaveBalanceDifference(b.Id, b.EmployeeId, b.LeaveType, b.Year, b.TotalEntitlement, b.Used, entitlementLines, usedLines);
    }

    /// <summary>Counts the agency's differences and records the count for the gauge.</summary>
    public static async Task<int> CountAsync(IContractsRepository repository, Guid tenantId, CancellationToken ct)
    {
        var count = await Differences(repository).CountAsync(ct);
        LastCountByTenant[tenantId] = count;
        _ = Gauge;
        return count;
    }
}
