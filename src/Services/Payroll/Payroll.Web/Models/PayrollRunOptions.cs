using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;

namespace Payroll.Web.Models;

/// <summary>PLAN-85 (P-11): the runs a filter offers. They only grow, so the list is the newest ones and says how many.</summary>
internal static class PayrollRunOptions
{
    private const int Shown = 50;

    public static Task<HrOptionList> NewestAsync(PayrollDbContext db, Guid? selected, CancellationToken ct) =>
        HrOptionList.ReadNewestAsync(
            db.PayrollRuns.AsNoTracking().OrderByDescending(r => r.RunDate).ThenByDescending(r => r.PeriodStart),
            r => r.Id, r => Label(r.PeriodStart, r.RunType, r.RunDate), Shown, $"آخر {Shown} تشغيلاً", selected, ct);

    /// <summary>A run by its month, its type and the day it was run: two runs of one month are told apart.</summary>
    public static string Label(DateTime periodStart, PayrollRunType type, DateTime runDate) =>
        FormattableString.Invariant($"{periodStart:yyyy-MM} — {EnumDisplayExtensions.GetDisplayName(type)} ({runDate:yyyy-MM-dd})");
}
