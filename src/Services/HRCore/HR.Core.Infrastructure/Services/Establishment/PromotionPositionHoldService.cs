using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Establishment;

/// <summary>What a hold command came to: the position held for the request, or the reason none was.</summary>
public sealed record PromotionHoldOutcome(bool Held, Guid? PositionId, string? PositionCode, string? Refusal);

/// <summary>
/// PLAN-74 (P-6, D-74-2): HR.Core's side of a promotion's position — the hold at the approval, the release at a rejection or a
/// cancellation. Each is idempotent by the promotion request (one row per request under a unique index; one held row per position under a
/// filtered unique index), and decided under the position's row lock inside the consumer's transaction, so a hold and a requisition on one
/// position, or two holds of the last position, are decided one after the other.
/// </summary>
public sealed class PromotionPositionHoldService(HRCoreDbContext db, PromotionPositionFinder finder)
{
    public const string NoVacancyLeft = "لم يعد في الدرجة المستهدفة منصب شاغر";
    public const string AlreadyReleased = "أُفرج عن حجز هذا الطلب أو نُفّذ؛ لا يُحجز له منصب";

    public async Task<PromotionHoldOutcome> HoldAsync(Guid requestId, Guid employeeId, string gradeCode, DateOnly effectiveDate, CancellationToken ct)
    {
        var existing = await db.PromotionPositionHolds.AsNoTracking().FirstOrDefaultAsync(h => h.PromotionRequestId == requestId, ct);
        if (existing is not null)
        {
            return existing.State == PromotionPositionHoldState.Held
                ? new PromotionHoldOutcome(true, existing.FundedPositionId, existing.PositionCode, null)
                : new PromotionHoldOutcome(false, null, null, AlreadyReleased);
        }

        foreach (var candidate in await finder.FreeAsync(employeeId, gradeCode, effectiveDate.Year, ct))
        {
            // Under the position's lock, «free» is read again: a requisition or another hold committed meanwhile is seen.
            await FreePositions.LockAsync(db, candidate.Id, ct);
            var position = await db.FundedPositions.FirstAsync(p => p.Id == candidate.Id, ct);
            await db.Entry(position).ReloadAsync(ct);
            if (!await FreePositions.IsFreeAsync(db, position, effectiveDate.Year, ct))
                continue;

            db.PromotionPositionHolds.Add(new PromotionPositionHold
            {
                PromotionRequestId = requestId,
                EmployeeId = employeeId,
                FundedPositionId = position.Id,
                PositionCode = position.PositionCode,
                State = PromotionPositionHoldState.Held,
                HeldAt = DateTime.UtcNow,
            });
            await SaveAsync(ct);
            return new PromotionHoldOutcome(true, position.Id, position.PositionCode, null);
        }

        return new PromotionHoldOutcome(false, null, null, NoVacancyLeft);
    }

    /// <summary>Releases the request's hold. A release of nothing records the release, so a hold that arrives after it takes nothing.</summary>
    public async Task<bool> ReleaseAsync(Guid requestId, Guid employeeId, string reason, CancellationToken ct)
    {
        var hold = await db.PromotionPositionHolds.FirstOrDefaultAsync(h => h.PromotionRequestId == requestId, ct);
        if (hold is null)
        {
            db.PromotionPositionHolds.Add(new PromotionPositionHold
            {
                PromotionRequestId = requestId,
                EmployeeId = employeeId,
                State = PromotionPositionHoldState.Released,
                ReleasedAt = DateTime.UtcNow,
                ReleaseReason = Truncate(reason),
            });
            await SaveAsync(ct);
            return false;
        }

        if (hold.State != PromotionPositionHoldState.Held)
            return false;
        hold.State = PromotionPositionHoldState.Released;
        hold.ReleasedAt = DateTime.UtcNow;
        hold.ReleaseReason = Truncate(reason);
        await SaveAsync(ct);
        return true;
    }

    private static string? Truncate(string? value) =>
        value is null || value.Length <= PromotionPositionHold.ReasonMaxLength ? value : value[..PromotionPositionHold.ReasonMaxLength];

    /// <summary>A unique violation (two holds of one position, or one request twice at once) is the concurrency failure the bus retries.</summary>
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            throw new DbUpdateConcurrencyException("PLAN-74: the position or the request was held concurrently; retried.", ex);
        }
    }
}
