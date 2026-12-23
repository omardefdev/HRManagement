using IDCard.Domain.Enums;

namespace IDCard.Domain.Services;

/// <summary>PLAN-77 (P-7): why a card was revoked, as <c>ICardRevoked</c> carries it — a code, never the text a person wrote.</summary>
public static class CardRevocationReasons
{
    /// <summary>Revoked by a person on the card's page (<c>Revoke</c>).</summary>
    public const string Revoked = "revoked";

    /// <summary>Revoked by the urgent path (a report, then the revocation).</summary>
    public const string Urgent = "urgent";

    /// <summary>Revoked when its substitute was issued.</summary>
    public const string Replaced = "replaced";

    /// <summary>PLAN-77 (P-5): revoked by the migration that enforced one active card per employee; no message.</summary>
    public const string DuplicateActive = "duplicate-active";
}

/// <summary>
/// PLAN-77 (P-4, P-5, P-7): the rules of a card's issue from its approved request — what is refused, by name, and what the card is made of.
/// </summary>
public static class CardIssuanceRules
{
    /// <summary>PLAN-46's text, kept.</summary>
    public const string NotApprovedMessage = "تُعالَج الطلبات المعتمدة فقط.";
    public const string CancelledMessage = "الطلب ملغى؛ لا يُعالَج ولا تصدر منه بطاقة.";
    public const string AlreadyProcessedMessage = "عولج هذا الطلب وصدرت بطاقته سابقاً.";
    public const string NoDesignMessage = "اختر تصميم البطاقة قبل المعالجة.";
    public const string UnknownDesignMessage = "التصميم المختار غير موجود في هذه الجهة.";
    public const string HoldsActiveCardMessage = "للموظف بطاقة نشطة؛ اطلب بديلة لها من صفحتها";
    public const string ReplacedCardMismatchMessage = "البطاقة المستبدلة ليست لموظف هذا الطلب.";
    public const string SerialUnavailableMessage = "تعذّر توليد الرقم التسلسلي؛ لم تصدر البطاقة.";
    public const string ConcurrentMessage = "تغيّر الطلب أو بطاقات الموظف أثناء المعالجة؛ لم تصدر بطاقة. أعد تحميل الصفحة.";

    /// <summary>The reason a replaced card carries (P-7).</summary>
    public static string ReplacedReason(string serial) => Bounded($"استُبدلت ببطاقة {serial}", 500);

    /// <summary>The reason the migration gave each duplicate it revoked (P-5).</summary>
    public const string DuplicateActiveReason = "بطاقة نشطة مكررة — أُبطلت عند فرض بطاقة نشطة واحدة";

    /// <summary>D-77-3: the issue's day plus the design's validity in days, or the default months for a design that sets none.</summary>
    public static DateOnly ExpiryFor(DateOnly issueDay, int validityDays, int defaultMonths) =>
        validityDays > 0 ? issueDay.AddDays(validityDays) : issueDay.AddMonths(Math.Max(1, defaultMonths));

    /// <summary>
    /// P-7: what the replaced card becomes when its substitute is issued — an active or a lost card is revoked; an expired one stays expired; a
    /// revoked one stays as it is.
    /// </summary>
    public static CardStatus ReplacedCardBecomes(CardStatus status) => status switch
    {
        CardStatus.Active or CardStatus.Lost => CardStatus.Revoked,
        _ => status,
    };

    /// <summary>
    /// P-5: a request whose purpose is not a replacement is refused while its employee holds an active card; a replacement may be issued
    /// while the card it replaces is still active (it is revoked in the same transaction).
    /// </summary>
    public static bool HoldsBlockingActiveCard(CardRequestPurpose purpose, Guid? replacesCardId, IEnumerable<Guid> activeCardIds) =>
        activeCardIds.Any(id => purpose != CardRequestPurpose.Replacement || replacesCardId != id);

    public static string Bounded(string text, int max) => text.Length <= max ? text : text[..max];
}
