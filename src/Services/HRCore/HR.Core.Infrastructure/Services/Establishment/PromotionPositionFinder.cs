using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Establishment;

/// <summary>
/// PLAN-74 (P-6, D-74-2): the free funded positions of a grade for an employee's promotion — in his unit or above it, the nearest unit
/// first, then by position code — by the one definition of «free» (<see cref="FundedPositionAvailability"/>), inside the budget year of
/// the promotion's date. Reads only; the hold takes one under its unique indexes.
/// </summary>
public sealed class PromotionPositionFinder(HRCoreDbContext db)
{
    private const int MaxDepth = 32;

    /// <summary>The employee's unit and its ancestors, nearest first (the parent chain; a unit's path is not trusted to be filled).</summary>
    public async Task<IReadOnlyList<Guid>> UnitChainAsync(Guid employeeId, CancellationToken ct)
    {
        var unit = await db.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.PrimaryOrgUnitId).FirstOrDefaultAsync(ct);
        var chain = new List<Guid>();
        while (unit is Guid current && chain.Count < MaxDepth && !chain.Contains(current))
        {
            chain.Add(current);
            unit = await db.OrgUnits.AsNoTracking().Where(o => o.Id == current).Select(o => o.ParentId).FirstOrDefaultAsync(ct);
        }

        return chain;
    }

    /// <summary>The free positions of <paramref name="gradeCode"/> for the employee, the first being the one a hold takes.</summary>
    public async Task<IReadOnlyList<FundedPosition>> FreeAsync(Guid employeeId, string gradeCode, int budgetYear, CancellationToken ct)
    {
        var chain = (await UnitChainAsync(employeeId, ct)).ToList();
        if (chain.Count == 0)
            return [];
        var code = gradeCode.Trim();
        var candidates = await FreePositions.Query(db, budgetYear)
            .Where(p => p.GradeCode == code && chain.Contains(p.OrgUnitId))
            .ToListAsync(ct);
        return candidates.OrderBy(p => chain.IndexOf(p.OrgUnitId)).ThenBy(p => p.PositionCode, StringComparer.Ordinal).ToList();
    }
}

/// <summary>PLAN-74 (P-6): <see cref="FundedPositionAvailability"/> as a query, for the readers that look for free positions in bulk.</summary>
public static class FreePositions
{
    public static IQueryable<FundedPosition> Query(HRCoreDbContext db, int? budgetYear = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        var blocking = RequisitionWorkflowRules.BlockingStatuses;
        return db.FundedPositions.Where(p =>
            p.Status == FundedPositionStatus.Vacant
            && p.OccupantEmployeeId == null
            && !db.RecruitmentRequisitions.Any(r => r.FundedPositionId == p.Id && blocking.Contains(r.Status))
            && !db.PromotionPositionHolds.Any(h => h.FundedPositionId == p.Id && h.State == PromotionPositionHoldState.Held)
            && (budgetYear == null || p.BudgetYear == budgetYear));
    }

    /// <summary>Whether a promotion holds the position (its active hold).</summary>
    public static Task<bool> IsHeldAsync(HRCoreDbContext db, Guid positionId, CancellationToken ct) =>
        db.PromotionPositionHolds.AnyAsync(h => h.FundedPositionId == positionId && h.State == PromotionPositionHoldState.Held, ct);

    /// <summary>Whether the position is free by the one definition (the requisitions and the holds read from the database).</summary>
    public static async Task<bool> IsFreeAsync(HRCoreDbContext db, FundedPosition position, int? budgetYear, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(position);
        var blocking = RequisitionWorkflowRules.BlockingStatuses;
        var requisitioned = await db.RecruitmentRequisitions.AnyAsync(r => r.FundedPositionId == position.Id && blocking.Contains(r.Status), ct);
        return FundedPositionAvailability.IsFree(position, requisitioned, await IsHeldAsync(db, position.Id, ct), budgetYear);
    }

    /// <summary>
    /// The position's row lock (<c>FOR UPDATE</c>) inside the caller's transaction: a hold and a requisition on one position are decided one
    /// after the other, each seeing what the other committed. Nothing outside a relational transaction.
    /// </summary>
    public static async Task LockAsync(HRCoreDbContext db, Guid positionId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is null)
            return;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"FundedPositions\" WHERE \"Id\" = {positionId} FOR UPDATE", ct);
    }

    /// <summary>
    /// PLAN-74 (P-6): saves a requisition that takes <paramref name="positionId"/> under the position's lock, refusing a position a promotion
    /// holds (a hold that committed meanwhile is seen). Returns the refusal, or null when saved.
    /// </summary>
    public static async Task<string?> SaveRequisitionAsync(HRCoreDbContext db, Guid positionId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (!db.Database.IsRelational())
        {
            if (await IsHeldAsync(db, positionId, ct))
                return FundedPositionAvailability.HeldForPromotion;
            await db.SaveChangesAsync(ct);
            return null;
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockAsync(db, positionId, ct);
            if (await IsHeldAsync(db, positionId, ct))
            {
                await tx.RollbackAsync(ct);
                return FundedPositionAvailability.HeldForPromotion;
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (string?)null;
        });
    }
}
