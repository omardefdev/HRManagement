using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>What a new balance is: its employee, type and year, its entitlement and the date that entitlement counts from.</summary>
/// <param name="EntitlementFrom">The service start date the entitlement was cut to inside its year; empty means 1 January (a whole year).</param>
public sealed record LeaveBalanceOpening(
    Guid EmployeeId,
    LeaveType LeaveType,
    int Year,
    int Entitlement,
    DateOnly? EntitlementFrom = null,
    Guid? TenantId = null,
    Guid? BalanceId = null,
    DateTime? CreatedAtUtc = null);

/// <summary>Who and what a movement comes from.</summary>
public sealed record LeaveBalanceMovement(LeaveBalanceEntrySource Source, string SourceRef, Guid? ActorId = null, string? Note = null);

/// <summary>
/// PLAN-71 (§1, P-4): the only code that creates a leave balance, changes its <c>TotalEntitlement</c> or <c>Used</c>, or writes a ledger line.
/// Each change and its line go into the caller's transaction together: a change is a guarded row count (two approvals cannot overdraw,
/// an entitlement never falls below the used days or below zero), and its line is added to the context and committed by the caller's
/// save. A method that changes a row by count refuses to run outside a transaction (<see cref="IContractsRepository.IsInTransaction"/>).
/// The unique indexes make a repeated movement impossible: one balance per employee, type and year; one line per balance, kind, side
/// and source item. <c>Lva071LedgerArchitectureTests</c> keeps every other writer out.
/// </summary>
public static class LeaveBalanceLedger
{
    /// <summary>The source of the lines the migration wrote for the balances that existed before the ledger.</summary>
    public const string MigrationSourceRef = "LVA071-migration";

    public const string OutsideTransactionError = "PLAN-71: a leave balance changes only inside its caller's transaction (LeaveBalanceLedger).";

    /// <summary>
    /// A new balance with its first entitlement line (<paramref name="kind"/>: Accrual, Opening) and, when <paramref name="usedDays"/> is
    /// positive, its used days as a line of <paramref name="usedKind"/>. Added to the context; the caller saves. A balance that already
    /// exists for the employee, type and year makes the save fail on the unique index: callers look first.
    /// </summary>
    public static async Task<LeaveBalance> CreateAsync(
        IContractsRepository repository,
        LeaveBalanceOpening opening,
        LeaveBalanceEntryKind kind,
        LeaveBalanceMovement movement,
        CancellationToken ct,
        int usedDays = 0,
        LeaveBalanceEntryKind usedKind = LeaveBalanceEntryKind.Debit)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(movement);
        if (opening.Entitlement < 0)
            throw new ArgumentOutOfRangeException(nameof(opening), "An entitlement is never negative.");
        if (usedDays < 0 || usedDays > opening.Entitlement)
            throw new ArgumentOutOfRangeException(nameof(usedDays), "Used days lie between zero and the entitlement.");

        var balance = new LeaveBalance
        {
            EmployeeId = opening.EmployeeId,
            LeaveType = opening.LeaveType,
            Year = opening.Year,
            TotalEntitlement = opening.Entitlement,
            Used = usedDays,
            EntitlementFrom = opening.EntitlementFrom
        };
        if (opening.TenantId is Guid tenant)
            balance.TenantId = tenant;
        if (opening.BalanceId is Guid id)
            balance.Id = id;
        if (opening.CreatedAtUtc is DateTime created)
        {
            balance.CreatedAt = created;
            balance.UpdatedAt = created;
        }

        await repository.AddAsync(balance, ct);
        await repository.AddAsync(Line(balance.Id, balance.TenantId, kind, LeaveBalanceSide.Entitlement, opening.Entitlement, movement), ct);
        if (usedDays > 0)
            await repository.AddAsync(Line(balance.Id, balance.TenantId, usedKind, LeaveBalanceSide.Used, usedDays, movement), ct);
        return balance;
    }

    /// <summary>
    /// An approved leave's debit: <c>Used + days &lt;= TotalEntitlement</c> as a row count, and its <c>Debit</c> line. False (nothing
    /// changed) when the days do not fit — the caller undoes its claim.
    /// </summary>
    public static async Task<bool> TryDebitAsync(
        IContractsRepository repository, Guid balanceId, int days, Guid leaveRequestId, Guid? actorId, CancellationToken ct)
    {
        RequireTransaction(repository);
        if (days <= 0)
            return true;

        var tenant = await TenantOfAsync(repository, balanceId, ct);
        var rows = await repository.LeaveBalances
            .Where(b => b.Id == balanceId && b.Used + days <= b.TotalEntitlement)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(b => b.Used, b => b.Used + days)
                    .SetProperty(b => b.UpdatedAt, _ => DateTime.UtcNow),
                ct);
        if (rows == 0)
            return false;

        await repository.AddAsync(Line(balanceId, tenant, LeaveBalanceEntryKind.Debit, LeaveBalanceSide.Used, days,
            new LeaveBalanceMovement(LeaveBalanceEntrySource.LeaveRequest, RequestRef(leaveRequestId), actorId)), ct);
        return true;
    }

    /// <summary>
    /// A cancelled leave's days given back, with a <c>Credit</c> line. A leave approved through the ledger gives back exactly what its
    /// <c>Debit</c> lines took. A leave approved before the ledger (its days are inside the migration's opening debit) gives back what the
    /// older rule gave — its days, never more than the balance's used days — so the balance still equals its lines; unless
    /// <paramref name="creditWithoutDebitLine"/> is false (a type that no longer uses a balance). Returns the days given back (zero:
    /// nothing changed, no line).
    /// </summary>
    public static async Task<int> CreditForCancellationAsync(
        IContractsRepository repository, Guid balanceId, LeaveRequest request, Guid? actorId, CancellationToken ct, bool creditWithoutDebitLine = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireTransaction(repository);
        var requestRef = RequestRef(request.Id);
        var debited = await repository.LeaveBalanceEntries
            .Where(e => e.LeaveBalanceId == balanceId && e.Kind == LeaveBalanceEntryKind.Debit && e.SourceRef == requestRef)
            .SumAsync(e => e.Days, ct);

        var tenant = await TenantOfAsync(repository, balanceId, ct);
        int credited;
        if (debited > 0)
        {
            var rows = await repository.LeaveBalances
                .Where(b => b.Id == balanceId && b.Used >= debited)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(b => b.Used, b => b.Used - debited)
                        .SetProperty(b => b.UpdatedAt, _ => DateTime.UtcNow),
                    ct);
            if (rows == 0)
                throw new InvalidOperationException(
                    $"PLAN-71: balance {balanceId} holds fewer used days than its leave's debit lines ({debited}); the reconciliation shows it.");
            credited = debited;
        }
        else
        {
            // A type that no longer uses a balance (PLAN-71 P-8) debited nothing for this request: nothing to give back.
            if (!creditWithoutDebitLine)
                return 0;

            // Before the ledger the cancellation took the days back down to zero at most (Math.Max(0, Used - days)). The same here, by
            // a row count on the value read, so the line says exactly what moved.
            var used = await repository.LeaveBalances.Where(b => b.Id == balanceId).Select(b => b.Used).SingleAsync(ct);
            credited = Math.Min(Math.Max(0, request.DurationDays), used);
            if (credited == 0)
                return 0;
            var rows = await repository.LeaveBalances
                .Where(b => b.Id == balanceId && b.Used == used)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(b => b.Used, b => b.Used - credited)
                        .SetProperty(b => b.UpdatedAt, _ => DateTime.UtcNow),
                    ct);
            if (rows == 0)
                throw new DbUpdateConcurrencyException($"PLAN-71: balance {balanceId} changed while its leave was cancelled; try again.");
        }

        await repository.AddAsync(Line(balanceId, tenant, LeaveBalanceEntryKind.Credit, LeaveBalanceSide.Used, -credited,
            new LeaveBalanceMovement(LeaveBalanceEntrySource.LeaveRequest, requestRef, actorId)), ct);
        return credited;
    }

    /// <summary>
    /// A change of the entitlement by <paramref name="delta"/> days (an adjustment, a carry-over, an expiry, an opening file's
    /// correction), with its line. False (nothing changed) when the entitlement would fall below zero or below the used days.
    /// </summary>
    public static async Task<bool> TryMoveEntitlementAsync(
        IContractsRepository repository, Guid balanceId, int delta, LeaveBalanceEntryKind kind, LeaveBalanceMovement movement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(movement);
        RequireTransaction(repository);
        if (delta == 0)
            return true;

        var tenant = await TenantOfAsync(repository, balanceId, ct);
        var rows = await repository.LeaveBalances
            .Where(b => b.Id == balanceId && b.TotalEntitlement + delta >= 0 && b.TotalEntitlement + delta >= b.Used)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(b => b.TotalEntitlement, b => b.TotalEntitlement + delta)
                    .SetProperty(b => b.UpdatedAt, _ => DateTime.UtcNow),
                ct);
        if (rows == 0)
            return false;

        await repository.AddAsync(Line(balanceId, tenant, kind, LeaveBalanceSide.Entitlement, delta, movement), ct);
        return true;
    }

    /// <summary>
    /// A change of the used days by <paramref name="delta"/> outside a leave (an opening file's used days), with its line. False when the
    /// used days would fall below zero or pass the entitlement.
    /// </summary>
    public static async Task<bool> TryMoveUsedAsync(
        IContractsRepository repository, Guid balanceId, int delta, LeaveBalanceEntryKind kind, LeaveBalanceMovement movement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(movement);
        RequireTransaction(repository);
        if (delta == 0)
            return true;

        var tenant = await TenantOfAsync(repository, balanceId, ct);
        var rows = await repository.LeaveBalances
            .Where(b => b.Id == balanceId && b.Used + delta >= 0 && b.Used + delta <= b.TotalEntitlement)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(b => b.Used, b => b.Used + delta)
                    .SetProperty(b => b.UpdatedAt, _ => DateTime.UtcNow),
                ct);
        if (rows == 0)
            return false;

        await repository.AddAsync(Line(balanceId, tenant, kind, LeaveBalanceSide.Used, delta, movement), ct);
        return true;
    }

    /// <summary>
    /// PLAN-71 (P-10): the repair of an approved leave whose days are already in the balance's used days but have no line — the days the
    /// lines do not explain (<c>Used</c> minus the used side's lines) cover it. Writes only its <c>Debit</c> line (the used days do not
    /// move), so the balance equals its lines again. False with nothing written otherwise: an adjustment is the way.
    /// </summary>
    public static async Task<(bool Done, int Used, int Explained)> TryRecordMissingDebitAsync(
        IContractsRepository repository, Guid balanceId, LeaveRequest request, LeaveBalanceMovement movement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(movement);
        RequireTransaction(repository);
        var balance = await repository.LeaveBalances.AsNoTracking().Where(b => b.Id == balanceId)
            .Select(b => new { b.Used, b.TenantId }).SingleAsync(ct);
        var explained = await repository.LeaveBalanceEntries
            .Where(e => e.LeaveBalanceId == balanceId && e.Side == LeaveBalanceSide.Used)
            .SumAsync(e => e.Days, ct);
        if (request.DurationDays <= 0 || balance.Used - explained < request.DurationDays)
            return (false, balance.Used, explained);

        await repository.AddAsync(Line(balanceId, balance.TenantId, LeaveBalanceEntryKind.Debit, LeaveBalanceSide.Used, request.DurationDays,
            movement with { SourceRef = RequestRef(request.Id) }), ct);
        return (true, balance.Used, explained);
    }

    /// <summary>The source reference of a leave request's lines.</summary>
    public static string RequestRef(Guid leaveRequestId) => leaveRequestId.ToString("D");

    private static void RequireTransaction(IContractsRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (!repository.IsInTransaction)
            throw new InvalidOperationException(OutsideTransactionError);
    }

    private static Task<Guid> TenantOfAsync(IContractsRepository repository, Guid balanceId, CancellationToken ct) =>
        repository.LeaveBalances.AsNoTracking().Where(b => b.Id == balanceId).Select(b => b.TenantId).SingleAsync(ct);

    private static LeaveBalanceEntry Line(
        Guid balanceId, Guid tenantId, LeaveBalanceEntryKind kind, LeaveBalanceSide side, int days, LeaveBalanceMovement movement)
    {
        var sourceRef = movement.SourceRef.Length > LeaveBalanceEntry.SourceRefMaxLength
            ? movement.SourceRef[..LeaveBalanceEntry.SourceRefMaxLength]
            : movement.SourceRef;
        return new LeaveBalanceEntry
        {
            LeaveBalanceId = balanceId,
            TenantId = tenantId,
            Kind = kind,
            Side = side,
            Days = days,
            Source = movement.Source,
            SourceRef = sourceRef,
            ActorId = movement.ActorId,
            Note = movement.Note is { Length: > 300 } note ? note[..300] : movement.Note
        };
    }
}
