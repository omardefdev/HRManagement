using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-72: an opening decision (approve, execute, activate) is checked; a closing one (cancel, reject, close, the saga's end) only takes the lock.</summary>
public enum MovementDecisionMode
{
    Opening,
    Closing,
}

/// <summary>PLAN-72: one decision on one movement — its kind and id, and the agency and employee whose lock it takes.</summary>
public sealed record MovementDecision(MovementKind Kind, Guid RequestId, Guid TenantId, Guid EmployeeId, MovementDecisionMode Mode);

/// <summary>What the decision's own step found once it re-read its request under the lock.</summary>
public sealed class MovementPreparation
{
    private MovementPreparation(OpenMovement? candidate, string? stop, bool warning)
    {
        Candidate = candidate;
        StopMessage = stop;
        IsWarning = warning;
    }

    /// <summary>The movement the decision would open or carry out (an opening decision names it).</summary>
    public OpenMovement? Candidate { get; }

    public string? StopMessage { get; }

    public bool IsWarning { get; }

    public static MovementPreparation Proceed(OpenMovement candidate) => new(candidate, null, false);

    public static MovementPreparation ProceedClosing() => new(null, null, false);

    /// <summary>The request's state no longer allows the decision: nothing is written.</summary>
    public static MovementPreparation Stop(string message, bool warning = false) => new(null, message, warning);
}

/// <summary>The guard's answer: applied, or refused with every reason; notices (a running leave) either way.</summary>
public sealed record MovementDecisionOutcome(
    bool Applied,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Notices,
    IReadOnlyList<MovementConflict> Conflicts,
    bool IsWarning)
{
    public string Message => string.Join(" | ", Reasons);

    internal static MovementDecisionOutcome Done(IReadOnlyList<string> notices) => new(true, [], notices, [], false);

    internal static MovementDecisionOutcome Refused(IReadOnlyList<string> reasons, IReadOnlyList<MovementConflict>? conflicts = null, bool warning = false) =>
        new(false, reasons, [], conflicts ?? [], warning);
}

/// <summary>PLAN-72 (P-5): the database's last word — the index and the constraints of migration MOV072.</summary>
public static class MovementConstraints
{
    public const string OneOpenTransfer = "UX_TransferRequests_OneOpenPerEmployee";
    public const string SecondmentPeriods = "EX_SecondmentRequests_OpenPeriodPerEmployee";
    public const string LoanPeriods = "EX_LoanAssignmentRequests_OpenPeriodPerEmployee";
    public const string DelegationPeriods = "EX_DelegationRequests_OpenPeriodPerEmployee";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { OneOpenTransfer, SecondmentPeriods, LoanPeriods, DelegationPeriods };

    /// <summary>A unique (23505) or exclusion (23P01) violation of one of the four, wherever EF wrapped it.</summary>
    public static bool IsViolation(Exception ex)
    {
        for (var e = (Exception?)ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ExclusionViolation } pg
                && pg.ConstraintName is { } name
                && All.Contains(name))
                return true;
        }

        return false;
    }
}

/// <summary>
/// PLAN-72 (§1, §3, P-5): the one entry for every change of a movement's state. Inside one transaction on the context's own
/// connection, through its execution strategy:
/// <list type="number">
/// <item><c>pg_advisory_xact_lock</c> on a key made of the agency and the employee (a parameter);</item>
/// <item>the decision's own step re-reads its request and checks its state (<paramref name="prepare"/>);</item>
/// <item>for an opening decision: the employee's eligibility, asked of its owners (P-6);</item>
/// <item>for an opening decision: the employee's open movements read and <see cref="MovementConflictRules.FindConflicts"/>;</item>
/// <item>the decision's change, its checklist and history lines and its messages through the outbox (<paramref name="apply"/>);</item>
/// <item>one save and the commit. A refusal rolls everything back and returns its reasons.</item>
/// </list>
/// A unique or exclusion violation of MOV072's constraints that reaches the database anyway is answered with the conflict's
/// message, not a 500. When the context is already inside a transaction (a consumer under the bus outbox) the guard joins it:
/// it takes the lock, works inside a savepoint, saves, and leaves the commit to the owner.
/// This is a unit of work in PLAN-40's sense: what the body stages is saved and committed here (the outbox scanner reads
/// <c>ExecuteAtomicAsync</c> as one).
/// </summary>
public sealed class MovementConflictGuard(
    MovementsDbContext db,
    IMovementLedgerQuery ledger,
    IEmployeeMovementEligibilityCheck eligibility,
    IOptions<MovementConflictOptions> options,
    ILogger<MovementConflictGuard> logger,
    TimeProvider? clock = null)
{
    private const string Savepoint = "mov072_decision";
    private const string ChangedWhileDeciding = "تغيّر الطلب أثناء القرار؛ أعد فتح الصفحة وأعد المحاولة";
    private const string ConstraintFallback = "يتعارض الطلب مع حركة مفتوحة أخرى للموظف؛ أعد فتح الصفحة وأعد المحاولة";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>A stable 64-bit key for the lock of one agency's employee (shared by all five kinds).</summary>
    public static long LockKey(Guid tenantId, Guid employeeId)
    {
        var text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"mov072-employee|{tenantId:D}|{employeeId:D}");
        return BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0);
    }

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);

    /// <summary>
    /// What a decision on <paramref name="candidate"/> would meet now, without the lock (the details pages): the eligibility's
    /// reasons and notices, and the conflicts. It may be stale; the decision checks again.
    /// </summary>
    public async Task<(EmployeeMovementEligibility Eligibility, IReadOnlyList<MovementConflict> Conflicts)> PreviewAsync(
        OpenMovement candidate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var status = await CheckEligibilityAsync(candidate.EmployeeId, ct);
        var on = MovementConflictRules.DecisionDate(candidate, Today);
        var conflicts = MovementConflictRules.FindConflicts(
            candidate, await ledger.OpenMovementsAsync(candidate.EmployeeId, on, ct), on, options.Value);
        return (status, conflicts);
    }

    /// <summary>Runs one decision under the employee's lock (see the class).</summary>
    public async Task<MovementDecisionOutcome> ExecuteAtomicAsync(
        MovementDecision decision,
        Func<CancellationToken, Task<MovementPreparation>> prepare,
        Func<CancellationToken, Task<string?>> apply,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(prepare);
        ArgumentNullException.ThrowIfNull(apply);

        OpenMovement? candidate = null;
        try
        {
            if (!db.Database.IsRelational())
            {
                // The EF in-memory test provider has no transaction and no lock: the steps alone.
                var plain = await DecideAsync(decision, prepare, apply, c => candidate = c, ct);
                if (plain.Applied)
                    await db.SaveChangesAsync(ct);
                else
                    db.ChangeTracker.Clear();
                return plain;
            }

            if (db.Database.CurrentTransaction is { } owner)
                return await JoinedAsync(owner, decision, prepare, apply, c => candidate = c, ct);

            if (db.ChangeTracker.HasChanges())
                throw new InvalidOperationException("PLAN-72: the guard is the decision's unit of work; stage nothing before it.");

            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(
                (decision, prepare, apply),
                async (_, state, token) =>
                {
                    db.ChangeTracker.Clear();
                    await using var tx = await db.Database.BeginTransactionAsync(token);
                    await LockAsync(state.decision, token);
                    var outcome = await DecideAsync(state.decision, state.prepare, state.apply, c => candidate = c, token);
                    if (outcome.Applied)
                    {
                        await db.SaveChangesAsync(token);
                        await tx.CommitAsync(token);
                    }
                    else
                    {
                        await tx.RollbackAsync(token);
                        db.ChangeTracker.Clear();
                    }

                    return outcome;
                },
                verifySucceeded: null,
                ct);
        }
        catch (Exception ex) when (MovementConstraints.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            logger.LogWarning("PLAN-72: a {Kind} decision met a movement constraint in the database; refused", decision.Kind);
            return await ConstraintRefusalAsync(candidate, ct);
        }
    }

    private async Task<MovementDecisionOutcome> JoinedAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction owner,
        MovementDecision decision,
        Func<CancellationToken, Task<MovementPreparation>> prepare,
        Func<CancellationToken, Task<string?>> apply,
        Action<OpenMovement> seen,
        CancellationToken ct)
    {
        // The context is not the guard's: what the owner staged before (a bus outbox's inbox state, a receipt) stays tracked. Only the
        // entries the decision itself changed are undone on a refusal, and the database work is undone to the savepoint.
        var before = db.ChangeTracker.Entries().ToDictionary(e => e.Entity, e => e.State, ReferenceEqualityComparer.Instance);
        OpenMovement? candidate = null;
        await LockAsync(decision, ct);
        await owner.CreateSavepointAsync(Savepoint, ct);
        try
        {
            var outcome = await DecideAsync(decision, prepare, apply, c => { candidate = c; seen(c); }, ct);
            if (outcome.Applied)
            {
                await db.SaveChangesAsync(ct);
                return outcome;
            }

            await owner.RollbackToSavepointAsync(Savepoint, ct);
            Undo(before);
            return outcome;
        }
        catch (Exception ex) when (MovementConstraints.IsViolation(ex))
        {
            await owner.RollbackToSavepointAsync(Savepoint, ct);
            Undo(before);
            logger.LogWarning("PLAN-72: a {Kind} decision met a movement constraint in the database; refused", decision.Kind);
            return await ConstraintRefusalAsync(candidate, ct);
        }
    }

    /// <summary>Puts back the entries a refused decision changed in a context it does not own; the owner's own entries stay as they were.</summary>
    private void Undo(IReadOnlyDictionary<object, EntityState> before)
    {
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (before.TryGetValue(entry.Entity, out var state) && state == entry.State)
                continue;
            if (!before.ContainsKey(entry.Entity))
            {
                entry.State = EntityState.Detached;
                continue;
            }

            entry.CurrentValues.SetValues(entry.OriginalValues);
            entry.State = state;
        }
    }

    private async Task LockAsync(MovementDecision decision, CancellationToken ct)
    {
        var key = LockKey(decision.TenantId, decision.EmployeeId);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", ct);
    }

    private async Task<MovementDecisionOutcome> DecideAsync(
        MovementDecision decision,
        Func<CancellationToken, Task<MovementPreparation>> prepare,
        Func<CancellationToken, Task<string?>> apply,
        Action<OpenMovement> seen,
        CancellationToken ct)
    {
        var preparation = await prepare(ct);
        if (preparation.StopMessage is { } stop)
            return MovementDecisionOutcome.Refused([stop], warning: preparation.IsWarning);

        IReadOnlyList<string> notices = [];
        if (decision.Mode == MovementDecisionMode.Opening)
        {
            var candidate = preparation.Candidate
                ?? throw new InvalidOperationException("PLAN-72: an opening decision names the movement it opens.");
            seen(candidate);
            if (candidate.Id != decision.RequestId || candidate.EmployeeId != decision.EmployeeId || candidate.Kind != decision.Kind)
                return MovementDecisionOutcome.Refused([ChangedWhileDeciding]);
            // P-7: a refusal names every reason — the period, the employee's status as its owners answer it, and each conflict.
            var reasons = new List<string>();
            if (MovementConflictRules.PeriodError(candidate) is { } periodError)
                reasons.Add(periodError);

            var status = await CheckEligibilityAsync(decision.EmployeeId, ct);
            if (!status.Allowed)
                reasons.AddRange(status.Reasons);
            notices = status.Notices;

            var on = MovementConflictRules.DecisionDate(candidate, Today);
            var conflicts = MovementConflictRules.FindConflicts(
                candidate, await ledger.OpenMovementsAsync(decision.EmployeeId, on, ct), on, options.Value);
            reasons.AddRange(conflicts.Select(c => c.Message));
            if (reasons.Count > 0)
                return MovementDecisionOutcome.Refused(reasons, conflicts);
        }

        if (await apply(ct) is { } lost)
            return MovementDecisionOutcome.Refused([lost], warning: true);
        return MovementDecisionOutcome.Done(notices);
    }

    /// <summary>D-72-4: any failure to read the employee's status refuses; the call's time is logged at every decision.</summary>
    private async Task<EmployeeMovementEligibility> CheckEligibilityAsync(Guid employeeId, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        EmployeeMovementEligibility answer;
        try
        {
            answer = await eligibility.CheckAsync(employeeId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "PLAN-72: the employee's eligibility could not be read; the movement is refused");
            answer = EmployeeMovementEligibility.CannotRead();
        }

        logger.LogInformation(
            "PLAN-72: movement eligibility answered in {ElapsedMs} ms (allowed: {Allowed})", watch.ElapsedMilliseconds, answer.Allowed);
        return answer;
    }

    private async Task<MovementDecisionOutcome> ConstraintRefusalAsync(OpenMovement? candidate, CancellationToken ct)
    {
        if (candidate is null)
            return MovementDecisionOutcome.Refused([ConstraintFallback]);
        var on = MovementConflictRules.DecisionDate(candidate, Today);
        var conflicts = MovementConflictRules.FindConflicts(
            candidate, await ledger.OpenMovementsAsync(candidate.EmployeeId, on, ct), on, options.Value);
        return conflicts.Count > 0
            ? MovementDecisionOutcome.Refused(conflicts.Select(c => c.Message).ToList(), conflicts)
            : MovementDecisionOutcome.Refused([ConstraintFallback]);
    }
}
