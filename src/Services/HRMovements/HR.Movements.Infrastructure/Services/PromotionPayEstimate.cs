using HR.Movements.Domain.Entities;

namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-74 (P-8): a promotion's pay estimate — Payroll's answer read again inside the approval and stored with it (the current and new grade
/// and base, the difference, the start, the pending difference, the time). The saga carries it to Payroll, which computes again and refuses
/// a different result. Never an instruction to pay.
/// </summary>
public static class PromotionPayEstimate
{
    public static void StoreWithApproval(PromotionRequest request, MovementPayEstimate estimate, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(estimate);
        var a = estimate.Usable ? estimate.Answer : null;
        request.PayEstimateCurrentGradeCode = a?.CurrentGradeCode;
        request.PayEstimateCurrentBase = a?.CurrentBase;
        request.PayEstimateNewGradeCode = a?.NewGradeCode;
        request.PayEstimateNewBase = a?.NewBase;
        request.PayEstimateDifference = a?.Difference;
        request.PayEstimateStartsFrom = a?.StartsFrom;
        request.PayEstimatePendingAmount = a?.PendingAmount;
        request.PayEstimateSkipsSettledMonth = a?.SkipsSettledMonth ?? false;
        request.PayEstimatedAt = a is null ? null : now;
    }

    /// <summary>An approval undone (a refused hold) leaves no estimate behind.</summary>
    public static void Clear(PromotionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.PayEstimateCurrentGradeCode = null;
        request.PayEstimateCurrentBase = null;
        request.PayEstimateNewGradeCode = null;
        request.PayEstimateNewBase = null;
        request.PayEstimateDifference = null;
        request.PayEstimateStartsFrom = null;
        request.PayEstimatePendingAmount = null;
        request.PayEstimateSkipsSettledMonth = false;
        request.PayEstimatedAt = null;
    }
}
