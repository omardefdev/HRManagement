using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Services;
using HRManagement.SharedKernel.Employment;

namespace HR.Movements.Web;

/// <summary>PLAN-73 (P-8): what the transfer's pay estimate says, in the words the page shows.</summary>
public enum TransferPayEstimateState
{
    /// <summary>No target grade: the transfer stays in the employee's grade and its base does not change; no estimate is needed.</summary>
    SameGrade,

    /// <summary>Payroll did not answer: the approval of a transfer that names a grade is refused (no guess).</summary>
    Unavailable,

    /// <summary>Payroll refuses the effect as asked (a result outside the grade's bounds, no pay profile, an unknown grade).</summary>
    Refused,

    /// <summary>The base rises by the target grade's scale value.</summary>
    Rise,

    /// <summary>The grade changes and the base does not (a base already above the target grade's scale value).</summary>
    NoBaseChange,
}

/// <summary>
/// PLAN-73 (P-8): the pay estimate a transfer's page shows beside the conflicts and the eligibility — Payroll's live answer while the request
/// is pending, the estimate stored with the approval after. A decrease cannot appear: a transfer never lowers the base (P-5).
/// </summary>
public sealed record TransferPayEstimateView
{
    public const string UnavailableText = "تعذّر حساب الأثر المالي";

    /// <summary>The exception's path, shown with the transfer's reference to quote.</summary>
    public const string ManualExceptionText = "فرق لا تبرره الدرجة يُطلب بطلب تغيير راتب يدوي في الرواتب، ويعتمده شخص ثانٍ";

    public required TransferPayEstimateState State { get; init; }
    public required string Reference { get; init; }
    public string? TargetGradeCode { get; init; }
    public string? Refusal { get; init; }
    public string? CurrentGradeCode { get; init; }
    public decimal? CurrentBase { get; init; }
    public string? NewGradeCode { get; init; }
    public decimal? NewBase { get; init; }
    public decimal? Difference { get; init; }
    public DateOnly? StartsFrom { get; init; }
    public bool SkipsSettledMonth { get; init; }
    public decimal? PendingAmount { get; init; }
    public DateOnly? PendingFrom { get; init; }
    public DateOnly? PendingTo { get; init; }

    /// <summary>When the estimate was stored with the approval; null for a live one.</summary>
    public DateTime? StoredAt { get; init; }

    /// <summary>The approval needs nothing more from the estimate (it is usable, or not needed).</summary>
    public bool AllowsApproval => State is TransferPayEstimateState.SameGrade or TransferPayEstimateState.Rise or TransferPayEstimateState.NoBaseChange;

    public static string ReferenceOf(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    /// <summary>A pending request: Payroll's answer now (none is asked without a target grade).</summary>
    public static TransferPayEstimateView Live(TransferRequest t, MovementPayEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(estimate);
        var reference = ReferenceOf(t.Id);
        if (string.IsNullOrWhiteSpace(t.TargetPayGradeCode))
            return new TransferPayEstimateView { State = TransferPayEstimateState.SameGrade, Reference = reference };
        if (!estimate.Available || estimate.Answer is null)
            return new TransferPayEstimateView { State = TransferPayEstimateState.Unavailable, Reference = reference, TargetGradeCode = t.TargetPayGradeCode };
        if (estimate.Answer.Refusal is { } refusal)
            return new TransferPayEstimateView
            {
                State = TransferPayEstimateState.Refused,
                Reference = reference,
                TargetGradeCode = t.TargetPayGradeCode,
                Refusal = refusal,
            };
        return From(estimate.Answer, reference, t.TargetPayGradeCode, null);
    }

    /// <summary>An approved, executed or closed request: the estimate stored with the approval, if one was.</summary>
    public static TransferPayEstimateView Stored(TransferRequest t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var reference = ReferenceOf(t.Id);
        if (t.PayEstimatedAt is null)
            return new TransferPayEstimateView { State = TransferPayEstimateState.SameGrade, Reference = reference };
        return new TransferPayEstimateView
        {
            State = t.PayEstimateDifference is > 0 ? TransferPayEstimateState.Rise : TransferPayEstimateState.NoBaseChange,
            Reference = reference,
            TargetGradeCode = t.TargetPayGradeCode,
            CurrentGradeCode = t.PayEstimateCurrentGradeCode,
            CurrentBase = t.PayEstimateCurrentBase,
            NewGradeCode = t.PayEstimateNewGradeCode,
            NewBase = t.PayEstimateNewBase,
            Difference = t.PayEstimateDifference,
            StartsFrom = t.PayEstimateStartsFrom,
            SkipsSettledMonth = t.PayEstimateSkipsSettledMonth,
            PendingAmount = t.PayEstimatePendingAmount,
            StoredAt = t.PayEstimatedAt,
        };
    }

    /// <summary>
    /// PLAN-74 (P-8): a promotion's estimate — Payroll's live answer while the request is pending (a promotion always changes the grade, so
    /// one is always asked), the estimate stored with the approval after.
    /// </summary>
    public static TransferPayEstimateView ForPromotion(PromotionRequest p, MovementPayEstimate? live)
    {
        ArgumentNullException.ThrowIfNull(p);
        var reference = ReferenceOf(p.Id);
        if (p.PayEstimatedAt is DateTime storedAt)
        {
            return new TransferPayEstimateView
            {
                State = p.PayEstimateDifference is > 0 ? TransferPayEstimateState.Rise : TransferPayEstimateState.NoBaseChange,
                Reference = reference,
                TargetGradeCode = p.ToGradeCode,
                CurrentGradeCode = p.PayEstimateCurrentGradeCode,
                CurrentBase = p.PayEstimateCurrentBase,
                NewGradeCode = p.PayEstimateNewGradeCode,
                NewBase = p.PayEstimateNewBase,
                Difference = p.PayEstimateDifference,
                StartsFrom = p.PayEstimateStartsFrom,
                SkipsSettledMonth = p.PayEstimateSkipsSettledMonth,
                PendingAmount = p.PayEstimatePendingAmount,
                StoredAt = storedAt,
            };
        }

        if (live is null || !live.Available || live.Answer is null)
            return new TransferPayEstimateView { State = TransferPayEstimateState.Unavailable, Reference = reference, TargetGradeCode = p.ToGradeCode };
        return live.Answer.Refusal is { } refusal
            ? new TransferPayEstimateView { State = TransferPayEstimateState.Refused, Reference = reference, TargetGradeCode = p.ToGradeCode, Refusal = refusal }
            : From(live.Answer, reference, p.ToGradeCode, null);
    }

    private static TransferPayEstimateView From(MovementPayPreviewAnswer a, string reference, string? target, DateTime? storedAt) => new()
    {
        State = a.Difference is > 0 ? TransferPayEstimateState.Rise : TransferPayEstimateState.NoBaseChange,
        Reference = reference,
        TargetGradeCode = target,
        CurrentGradeCode = a.CurrentGradeCode,
        CurrentBase = a.CurrentBase,
        NewGradeCode = a.NewGradeCode,
        NewBase = a.NewBase,
        Difference = a.Difference,
        StartsFrom = a.StartsFrom,
        SkipsSettledMonth = a.SkipsSettledMonth,
        PendingAmount = a.PendingAmount,
        PendingFrom = a.PendingFrom,
        PendingTo = a.PendingTo,
        StoredAt = storedAt,
    };

    /// <summary>
    /// P-8: the estimate read again inside the approval is stored with it (the current and new grade and base, the difference, the start,
    /// the pending difference, the time); a transfer without a target grade stores none.
    /// </summary>
    public static void StoreWithApproval(TransferRequest t, MovementPayEstimate? estimate, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(t);
        var a = estimate is { Usable: true } ? estimate.Answer : null;
        t.PayEstimateCurrentGradeCode = a?.CurrentGradeCode;
        t.PayEstimateCurrentBase = a?.CurrentBase;
        t.PayEstimateNewGradeCode = a?.NewGradeCode;
        t.PayEstimateNewBase = a?.NewBase;
        t.PayEstimateDifference = a?.Difference;
        t.PayEstimateStartsFrom = a?.StartsFrom;
        t.PayEstimatePendingAmount = a?.PendingAmount;
        t.PayEstimateSkipsSettledMonth = a?.SkipsSettledMonth ?? false;
        t.PayEstimatedAt = a is null ? null : now;
    }
}
