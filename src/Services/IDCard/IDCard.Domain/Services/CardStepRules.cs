using IDCard.Domain.Entities;
using IDCard.Domain.Enums;

namespace IDCard.Domain.Services;

/// <summary>
/// PLAN-77 (P-7, G-IDA-04, D-77-4): each step of a card from its page — which state accepts it and what it is refused by. A button shows only in
/// the state its action accepts (the page asks these), and the action refuses every other state by its text.
/// </summary>
public static class CardStepRules
{
    public const int ReasonMaxLength = 500;

    public const string PrintNotActiveMessage = "تُطبع البطاقة النشطة فقط.";
    public const string DeliverNotActiveMessage = "تُسلَّم البطاقة النشطة فقط.";
    public const string DeliverNotPrintedMessage = "سجّل الطباعة أولاً قبل التسليم.";
    public const string AlreadyDeliveredMessage = "سُلّمت البطاقة سابقاً.";
    public const string DeliveryProofMessage = "إثبات التسليم مطلوب (نص إيصال واضح أو ملف) — لا يُقبل الافتراض «موقّع»";
    public const string ProxyDetailsMessage = "اذكر اسم الوكيل وما يثبت وكالته.";
    public const string LostReasonMessage = "سبب الفقد مطلوب.";
    public const string CannotMarkLostMessage = "لا يمكن وسم البطاقة مفقودة في حالتها الحالية.";
    public const string RevokeReasonMessage = "سبب الإبطال مطلوب.";
    public const string CannotRevokeMessage = "لا تُبطَل إلا بطاقة نشطة أو مفقودة.";
    public const string UrgentReasonMessage = "سبب البلاغ العاجل مطلوب.";
    public const string AlreadyReportedMessage = "للبطاقة بلاغ إبطال عاجل مفتوح.";
    public const string UrgentNeedsReasonMessage = "الإبطال العاجل يحتاج بلاغاً مسجلاً أو سبباً.";
    public const string NotExpiredMessage = "البطاقة غير منتهية أو غير نشطة.";
    public const string RenewStateMessage = "لا يُطلب بديل لبطاقة في حالتها الحالية.";
    public const string RenewOpenRequestMessage = "يوجد طلب بديل مفتوح لهذه البطاقة.";
    public const string RenewActiveSubstituteMessage = "للموظف بطاقة نشطة أخرى؛ لا يُطلب بديل لهذه البطاقة.";
    public const string CancelReasonMessage = "سبب الإلغاء مطلوب.";
    public const string ChangedMessage = "تغيّرت البطاقة أثناء العملية؛ لم يُحفظ شيء. أعد تحميل الصفحة.";

    public static bool CanPrint(IssuedCard card) => card.Status == CardStatus.Active;

    public static bool CanDeliver(IssuedCard card) =>
        card.Status == CardStatus.Active && card.DeliveryRecord?.PrintedAt is not null && card.DeliveryRecord.DeliveredAt is null;

    public static bool CanMarkLost(IssuedCard card) => CardIssuanceWorkflow.CanMarkLost(card.Status);

    public static bool CanRevoke(IssuedCard card) => CardIssuanceWorkflow.CanRevoke(card.Status);

    /// <summary>D-77-4: a report is recorded once, on a card that can be revoked.</summary>
    public static bool CanReportUrgent(IssuedCard card) => CanRevoke(card) && card.UrgentReportedAt is null;

    /// <summary>A report that waits for its revocation: its card can still be revoked (active or lost); an expired card's report is closed.</summary>
    public static bool HasOpenUrgentReport(IssuedCard card) => card.UrgentReportedAt is not null && CanRevoke(card);

    /// <summary>An active card past its last day (Damascus's <paramref name="today"/>): it may be marked expired.</summary>
    public static bool CanExpire(IssuedCard card, DateOnly today) =>
        card.Status == CardStatus.Active && card.ExpiresAt is { } expires && expires < today;

    public static bool CanRenew(IssuedCard card) => CardIssuanceWorkflow.CanRenew(card.Status, card.ExpiresAt);

    /// <summary>The edit (design, an earlier expiry) is for an active card only.</summary>
    public static bool CanEdit(IssuedCard card) => card.Status == CardStatus.Active;

    public const string EditNotActiveMessage = "تُعدَّل البطاقة النشطة فقط.";

    /// <summary>A delivery's proof: the holder, or a proxy with his name and what proves his authority; and a receipt (text or file).</summary>
    public static string? DeliveryRefusal(bool byProxy, string? proxyName, string? proxyAuthority, string? receipt, Guid? receiptFileId)
    {
        if (byProxy && (string.IsNullOrWhiteSpace(proxyName) || string.IsNullOrWhiteSpace(proxyAuthority)))
            return ProxyDetailsMessage;
        return CardDeliveryRules.HasDeliveryProof(receipt, receiptFileId) ? null : DeliveryProofMessage;
    }

    /// <summary>
    /// D-77-4: an open report is past its deadline when <paramref name="now"/> is later than the report plus its hours — at the exact hour it is
    /// not yet overdue.
    /// </summary>
    public static bool IsOverdue(IssuedCard card, DateTime now) =>
        HasOpenUrgentReport(card) && CardIssuanceWorkflow.IsRevokeSlaBreached(null, card.UrgentReportedAt!.Value, card.RevokeSlaHours, now);

    /// <summary>A reason a person wrote, trimmed and kept within its column; null when empty.</summary>
    public static string? Reason(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        return trimmed.Length <= ReasonMaxLength ? trimmed : trimmed[..ReasonMaxLength];
    }
}
