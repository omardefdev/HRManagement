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

    /// <summary>Review L1: the execution's refusal when Payroll's result is no longer the approved one (a month settled since the approval).</summary>
    public const string ChangedSinceApproval =
        "تغيّر الأثر المالي لهذا الترفيع منذ اعتماده (الدرجة أو الأساس الجديد أو بداية السريان)؛ لا يُنفَّذ بتقديره المعتمد: يُلغى الطلب مع ذكر السبب ويُسجَّل من جديد ليُعتمد بتقدير جديد";

    /// <summary>Whether Payroll's estimate read now is the one the approval stored — the three values Payroll compares before applying.</summary>
    public static bool MatchesApproval(PromotionRequest request, MovementPayEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(estimate);
        return estimate.Usable
               && string.Equals(request.PayEstimateNewGradeCode, estimate.Answer!.NewGradeCode, StringComparison.OrdinalIgnoreCase)
               && request.PayEstimateNewBase == estimate.Answer.NewBase
               && request.PayEstimateStartsFrom == estimate.Answer.StartsFrom;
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
