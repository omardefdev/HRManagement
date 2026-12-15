using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;

namespace Payroll.Application.Features.PayrollRuns;

/// <summary>
/// PLAN-73 (P-6): the version of each employee's pay profile a run's snapshot takes. A run takes the active version, and pays it for the days
/// of its own window — or for the whole month when that window does not reach the period (zero days). An automatic change (a movement)
/// makes its version active at once even when it starts on a later month's first day, so before this a run of the month the decision fell
/// in, calculated after it, paid the new salary for the whole month. Now an active version that starts after the period's last day is
/// replaced, for this run, by the version it replaced (its change request's current profile) when that one was in force on the period's
/// last day; the chain is followed back a few steps. Every other employee keeps exactly the version the run took before.
/// </summary>
public static class PayrollRunProfileSelection
{
    private const int MaxSteps = 12;

    public static async Task<List<EmployeePayProfile>> ForPeriodAsync(
        IPayrollRepository repository, List<EmployeePayProfile> active, DateOnly periodEnd, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(active);
        var late = active.Where(p => StartsAfter(p, periodEnd)).ToList();
        if (late.Count == 0)
            return active;

        var chosen = late.ToDictionary(p => p.Id, p => p);
        var pending = late.Select(p => p.Id).ToHashSet();
        for (var step = 0; step < MaxSteps && pending.Count > 0; step++)
        {
            var ids = pending.ToList();
            var replaced = await repository.PayProfileChangeRequests.AsNoTracking()
                .Where(r => r.State == PayProfileChangeState.Applied && r.AppliedProfileId != null && ids.Contains(r.AppliedProfileId.Value)
                            && r.CurrentProfileId != null)
                .Select(r => new { Version = r.AppliedProfileId!.Value, Previous = r.CurrentProfileId!.Value })
                .ToListAsync(ct);
            if (replaced.Count == 0)
                break;
            var previousIds = replaced.Select(r => r.Previous).Distinct().ToList();
            var previous = await repository.EmployeePayProfiles.AsNoTracking()
                .Include(p => p.PayGrade)
                .Where(p => previousIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

            pending.Clear();
            foreach (var link in replaced)
            {
                if (!previous.TryGetValue(link.Previous, out var older))
                    continue;
                // Which late version this link continues.
                var origin = chosen.FirstOrDefault(c => c.Value.Id == link.Version).Key;
                if (origin == Guid.Empty)
                    continue;
                chosen[origin] = older;
                if (InForceOn(older, periodEnd))
                    continue;
                if (StartsAfter(older, periodEnd))
                    pending.Add(older.Id);
            }
        }

        var substitute = chosen.Where(c => InForceOn(c.Value, periodEnd)).ToDictionary(c => c.Key, c => c.Value);
        return active.Select(p => substitute.TryGetValue(p.Id, out var inForce) ? inForce : p).ToList();
    }

    private static bool StartsAfter(EmployeePayProfile profile, DateOnly day) =>
        EmployeePayProfileVersioning.ToCalendarDate(profile.EffectiveFrom) > day;

    /// <summary>A version that held the day: started on or before it, and ended on or after it (or never). A placeholder never held one.</summary>
    private static bool InForceOn(EmployeePayProfile profile, DateOnly day) =>
        !EmployeePayProfileVersioning.IsPlaceholder(profile)
        && EmployeePayProfileVersioning.ToCalendarDate(profile.EffectiveFrom) <= day
        && (profile.EffectiveTo is not DateTime end || EmployeePayProfileVersioning.ToCalendarDate(end) >= day);
}
