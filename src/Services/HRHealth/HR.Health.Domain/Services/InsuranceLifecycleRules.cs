using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Domain.Services;

/// <summary>
/// An insurance card's lifecycle, written from <see cref="InsuranceCardStatus"/>: Draft (0), Active (1), Suspended (2), Expired (3),
/// Revoked (4). PLAN-79 (P-6, G-TBH-10): only a draft is edited; an active card changes only by its lifecycle — suspended with a reason,
/// activated again, renewed to a later last day, marked expired, revoked, cancelled. An employee holds one active card per provider (a
/// card with no provider is one provider): an activation, a resumption or a renewal that would make a second is refused, and the
/// partial unique index UX_InsuranceCards_OneActivePerProvider is the guarantee.
/// </summary>
public static class InsuranceLifecycleRules
{
    public const string SecondActiveCardMessage = "للموظف بطاقة نشطة لدى هذا المزوّد";
    public const string DuplicateSuspensionReason = "بطاقة نشطة مكررة — أُوقفت عند فرض بطاقة نشطة واحدة لكل مزوّد";
    public const string SuspensionReasonRequiredMessage = "سبب إيقاف البطاقة مطلوب";
    public const string RenewalDayMessage = "تاريخ الانتهاء الجديد يجب أن يكون بعد اليوم";
    public const string OnlyDraftEditedMessage = "لا تُعدَّل إلا بطاقة في حالة المسودة؛ البطاقة النشطة تتغير بإجراءات دورة حياتها فقط";
    public const int ReasonMaxLength = 500;

    /// <summary>The provider as the uniqueness compares it: trimmed and lower-cased, a missing one is the empty provider.</summary>
    public static string ProviderKey(string? provider) => (provider ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>The SQL of <see cref="ProviderKey"/>, for the index's computed column and the migration's data step.</summary>
    public const string ProviderKeySql = "lower(btrim(coalesce(\"Provider\", '')))";

    public static bool CanEdit(InsuranceCard card) =>
        !card.IsCancelled && card.Status == InsuranceCardStatus.Draft;

    /// <summary>A draft's activation, or a suspended card's resumption.</summary>
    public static bool CanActivate(InsuranceCard card) =>
        !card.IsCancelled && card.Status is InsuranceCardStatus.Draft or InsuranceCardStatus.Suspended;

    public static bool CanSuspend(InsuranceCard card) =>
        !card.IsCancelled && card.Status == InsuranceCardStatus.Active;

    /// <summary>An active card renewed to a later last day, or an expired one renewed back to active.</summary>
    public static bool CanRenew(InsuranceCard card) =>
        !card.IsCancelled && card.Status is InsuranceCardStatus.Active or InsuranceCardStatus.Expired;

    public static bool CanRevoke(InsuranceCard card) =>
        !card.IsCancelled && card.Status is InsuranceCardStatus.Active or InsuranceCardStatus.Suspended or InsuranceCardStatus.Draft;

    public static bool CanMarkExpired(InsuranceCard card, DateOnly? today = null)
    {
        if (card.IsCancelled) return false;
        var d = today ?? DateOnly.FromDateTime(DateTime.UtcNow);
        return card.Status == InsuranceCardStatus.Active && card.ExpiryDate < d;
    }

    public static void Activate(InsuranceCard card)
    {
        card.Status = InsuranceCardStatus.Active;
        card.SuspensionReason = null;
    }

    /// <summary>Suspends an active card with its reason; returns the refusal's message, or null.</summary>
    public static string? Suspend(InsuranceCard card, string? reason)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text))
            return SuspensionReasonRequiredMessage;
        card.Status = InsuranceCardStatus.Suspended;
        card.SuspensionReason = text.Length <= ReasonMaxLength ? text : text[..ReasonMaxLength];
        return null;
    }

    /// <summary>Renews the card to a new last day after today (an expired card becomes active again); returns the refusal, or null.</summary>
    public static string? Renew(InsuranceCard card, DateOnly? newExpiry, DateOnly today)
    {
        if (newExpiry is not DateOnly day || day <= today)
            return RenewalDayMessage;
        card.ExpiryDate = day;
        card.Status = InsuranceCardStatus.Active;
        card.SuspensionReason = null;
        return null;
    }

    public static void SoftCancel(InsuranceCard card, string? reason)
    {
        card.IsCancelled = true;
        card.CancelledAt = DateTime.UtcNow;
        card.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء بطاقة التأمين" : reason.Trim();
        if (card.Status is not InsuranceCardStatus.Revoked and not InsuranceCardStatus.Expired)
            card.Status = InsuranceCardStatus.Revoked;
    }

    /// <summary>
    /// PLAN-79 (P-6): a separation's compensation brings its cards back. Per provider, the newest (issue day, then id) comes back active
    /// unless the employee already holds an active card of that provider; every other one comes back suspended with the duplicate's
    /// reason. <paramref name="activeProviders"/> are the provider keys of the employee's other active cards.
    /// </summary>
    public static void Restore(IReadOnlyList<InsuranceCard> cards, IReadOnlySet<string> activeProviders)
    {
        foreach (var group in cards.GroupBy(c => ProviderKey(c.Provider)))
        {
            var first = !activeProviders.Contains(group.Key);
            foreach (var card in group.OrderByDescending(c => c.IssueDate).ThenByDescending(c => c.Id))
            {
                card.IsCancelled = false;
                card.CancelledAt = null;
                card.CancellationReason = null;
                if (first)
                {
                    Activate(card);
                    first = false;
                }
                else
                {
                    card.Status = InsuranceCardStatus.Suspended;
                    card.SuspensionReason = DuplicateSuspensionReason;
                }
            }
        }
    }
}
