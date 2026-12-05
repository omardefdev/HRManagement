using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;

namespace Payroll.Application.Services.EndOfService;

/// <summary>What the posted runs paid the employee: the end of the last regular period that paid him, the posted lines whose period ran past
/// the effective date, and the free correction recoveries a settlement takes.</summary>
public sealed record PaidHistory(
    DateOnly? LastPaidPeriodEnd,
    IReadOnlyList<EosPostedLineInput> PostedLinesPastEffective,
    IReadOnlyList<DeductionRecord> CorrectionRecoveries);

/// <summary>
/// PLAN-64 (§2): what was paid beyond the effective date. It reads <b>posted</b> regular runs only (an unposted run that includes a leaver
/// is PLAN-56's, the risk the reconciliation checklist records): each posted line of the employee whose period ends after the effective
/// date is recovered for the working days after it; and every free approved <c>CorrectionRecovery</c> of the employee — one whose
/// correction is posted and no run took — joins the settlement (PLAN-56's readiness note: a leaver has no later run to take it). The
/// recoveries are returned tracked: the settlement marks them in its own transaction.
/// </summary>
public static class OverpaymentDetector
{
    public static async Task<PaidHistory> LoadAsync(
        IPayrollRepository repository, Guid employeeId, DateOnly effectiveDate, Guid? settlementId, CancellationToken ct)
    {
        var posted = await (
                from line in repository.SalaryLines.AsNoTracking()
                join run in repository.PayrollRuns.AsNoTracking() on line.PayrollRunId equals run.Id
                where line.EmployeeId == employeeId
                      && run.RunType == PayrollRunType.Regular
                      && run.Status == PayrollRunStatus.Posted
                select new { LineId = line.Id, RunId = run.Id, run.PeriodStart, run.PeriodEnd, line.GrossPay })
            .ToListAsync(ct);

        DateOnly? lastPaid = posted.Count == 0 ? null : posted.Max(p => DateOnly.FromDateTime(p.PeriodEnd));
        var past = posted
            .Where(p => DateOnly.FromDateTime(p.PeriodEnd) > effectiveDate)
            .OrderBy(p => p.PeriodStart).ThenBy(p => p.LineId)
            .Select(p => new EosPostedLineInput(p.LineId, p.RunId, DateOnly.FromDateTime(p.PeriodStart), DateOnly.FromDateTime(p.PeriodEnd), p.GrossPay))
            .ToList();

        var recoveries = await repository.DeductionRecords
            .Where(d => d.EmployeeId == employeeId
                        && d.DeductionType == CorrectionRecovery.DeductionType
                        && d.AppliedInRunId == null
                        && d.ApprovalStatus == ManualInputApprovalStatus.Approved
                        && (d.SettledBySettlementId == null || d.SettledBySettlementId == settlementId))
            .OrderBy(d => d.DueDate).ThenBy(d => d.Id)
            .ToListAsync(ct);
        if (recoveries.Count > 0)
        {
            var byEmployee = new Dictionary<Guid, List<DeductionRecord>> { [employeeId] = recoveries.ToList() };
            await CorrectionRecoveryGate.KeepOnlyThoseOfPostedCorrectionsAsync(repository, byEmployee, ct);
            recoveries = byEmployee.TryGetValue(employeeId, out var kept) ? kept : [];
        }

        return new PaidHistory(lastPaid, past, recoveries);
    }
}
