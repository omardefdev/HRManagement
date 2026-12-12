using System.Globalization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>What a year's closing did in one agency.</summary>
public sealed record LeaveYearClosingResult(int Year, int Closed, int CarriedDays, int ExpiredDays, int Skipped, int Refused, string? Note, Guid? RunId);

/// <summary>
/// PLAN-71 (P-6, D-71-3): a year's closing, on or after the first day of the next year in Damascus, for the types whose policy has a
/// <see cref="LeavePolicy.CarryOverMaxDays"/>: for each balance of the closed year with days left, up to that many days are carried into
/// the new year's balance (a <c>CarryOver</c> line out of the old year and one into the new) and the rest expires (an <c>Expiry</c> line);
/// with no new-year balance (no longer in service) everything left expires. A policy with no value (the default until the legal catalog)
/// writes nothing, and the old year stays as it is — so the settlement, which counts the previous year's remaining days (D-SEP-3), is
/// unchanged. Each balance closes in its own transaction; a balance already closed (its lines carry the closing's reference) is skipped,
/// so the daily job can run it again. What the settlement should count once a value is set is LVA-D's and SEP's.
/// </summary>
public sealed class LeaveYearClosingService(IContractsRepository repository, TimeProvider clock)
{
    public const string NoValueNote = "لا قيمة ترحيل في سياسة أي نوع يُحتسب من رصيد؛ لا يُكتب شيء ويبقى رصيد السنة كما هو.";

    public static string ClosingRef(int year) => string.Create(CultureInfo.InvariantCulture, $"closing-{year}");

    private async Task<(bool Ok, int Carried, int Expired)> CloseOneAsync(
        Guid balanceId, Guid employeeId, LeaveType leaveType, int year, int cap, string reference, Guid? actorId, CancellationToken token)
    {
        var remaining = await repository.LeaveBalances.AsNoTracking().Where(b => b.Id == balanceId)
            .Select(b => b.TotalEntitlement - b.Used).SingleAsync(token);
        if (remaining <= 0)
            return (true, 0, 0);
        var next = await repository.LeaveBalances.AsNoTracking()
            .Where(b => b.EmployeeId == employeeId && b.LeaveType == leaveType && b.Year == year + 1)
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(token);
        var carry = next is null ? 0 : Math.Min(remaining, Math.Max(0, cap));
        var expire = remaining - carry;
        var movement = new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, reference, actorId);
        if (carry > 0
            && (!await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, balanceId, -carry, LeaveBalanceEntryKind.CarryOver, movement, token)
                || !await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, next!.Value, carry, LeaveBalanceEntryKind.CarryOver, movement, token)))
            throw new InvalidOperationException("PLAN-71: the carry-over was refused by the balance's guard.");
        if (expire > 0
            && !await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, balanceId, -expire, LeaveBalanceEntryKind.Expiry, movement, token))
            throw new InvalidOperationException("PLAN-71: the expiry was refused by the balance's guard.");
        return (true, carry, expire);
    }

    public async Task<LeaveYearClosingResult> CloseYearAsync(int year, Guid? actorId, CancellationToken ct)
    {
        var policies = await repository.LeavePolicies.AsNoTracking()
            .Where(p => p.UsesBalance && p.CarryOverMaxDays != null)
            .ToListAsync(ct);
        if (policies.Count == 0)
            return new LeaveYearClosingResult(year, 0, 0, 0, 0, 0, NoValueNote, null);

        var started = clock.GetUtcNow().UtcDateTime;
        var reference = ClosingRef(year);
        var types = policies.Select(p => p.LeaveType).ToList();
        var candidates = await repository.LeaveBalances.AsNoTracking()
            .Where(b => b.Year == year && types.Contains(b.LeaveType) && b.TotalEntitlement > b.Used)
            .Where(b => !repository.LeaveBalanceEntries.Any(e => e.LeaveBalanceId == b.Id && e.SourceRef == reference
                && (e.Kind == LeaveBalanceEntryKind.CarryOver || e.Kind == LeaveBalanceEntryKind.Expiry)))
            .Select(b => new { b.Id, b.EmployeeId, b.LeaveType })
            .ToListAsync(ct);

        int closed = 0, carriedDays = 0, expiredDays = 0, refused = 0;
        foreach (var candidate in candidates)
        {
            var cap = policies.First(p => p.LeaveType == candidate.LeaveType).CarryOverMaxDays!.Value;
            (bool Ok, int Carried, int Expired) outcome;
            try
            {
                outcome = await repository.ExecuteAtomicAsync(token => CloseOneAsync(candidate.Id, candidate.EmployeeId, candidate.LeaveType, year, cap, reference, actorId, token), ct);
            }
            catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
            {
                // A guard refused (the balance moved meanwhile) or the lines exist already: nothing of this balance was written; the next
                // run looks at it again.
                outcome = (false, 0, 0);
            }

            repository.ClearTracked();
            if (!outcome.Ok)
            {
                refused++;
                continue;
            }

            closed++;
            carriedDays += outcome.Carried;
            expiredDays += outcome.Expired;
        }

        var run = new LeaveYearRun
        {
            Year = year,
            Step = LeaveYearStep.Closing,
            Outcome = LeaveYearRunOutcome.Completed,
            Made = closed,
            Skipped = 0,
            Refused = refused,
            Details = string.Create(CultureInfo.InvariantCulture, $"رُحّل {carriedDays} يوماً وسقط {expiredDays} يوماً."),
            ActorId = actorId,
            StartedAt = started,
            FinishedAt = clock.GetUtcNow().UtcDateTime
        };
        await repository.AddAsync(run, ct);
        await repository.SaveChangesAsync(ct);
        return new LeaveYearClosingResult(year, closed, carriedDays, expiredDays, 0, refused, null, run.Id);
    }
}

/// <summary>
/// PLAN-71 (P-5, P-6): one agency's daily pass — the years a balance may be opened for (this one, and the next inside the window), then the
/// previous year's closing. Called by <c>LeaveYearOpeningJob</c> inside the agency.
/// </summary>
public sealed class LeaveYearRunner(
    LeaveEntitlementService entitlement,
    LeaveYearClosingService closing,
    Microsoft.Extensions.Options.IOptions<LeaveYearOpeningOptions> options,
    TimeProvider clock)
{
    public async Task<(IReadOnlyList<LeaveYearOpeningResult> Opened, LeaveYearClosingResult Closed)> RunDailyAsync(CancellationToken ct)
    {
        var today = LeaveYearClock.Today(clock);
        var opened = new List<LeaveYearOpeningResult>();
        foreach (var year in LeaveYearClock.OpenYears(today, options.Value.DaysAhead))
            opened.Add(await entitlement.OpenYearAsync(year, apply: true, actorId: null, ct));
        var closed = await closing.CloseYearAsync(today.Year - 1, actorId: null, ct);
        return (opened, closed);
    }
}
