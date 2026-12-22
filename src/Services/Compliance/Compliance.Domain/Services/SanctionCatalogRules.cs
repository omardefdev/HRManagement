using Compliance.Domain.Entities;
using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

/// <summary>
/// PLAN-76 (P-4, G-ER-04, D-ER-1): the catalogue's rules, pure. A type's parameters are coherent; the three people of a version are three:
/// whoever edited it never reviews, certifies or publishes it, the certifier is not the reviewer, and the publisher is the reviewer or the
/// certifier. An edit of a reviewed or certified draft returns it to a draft with both names cleared; a published version is never edited.
/// No legal value lives here: the values are the catalogue's.
/// </summary>
public static class SanctionCatalogRules
{
    public const string EditorReviewsMessage = "لا يراجع السلّم ولا يصادق عليه ولا ينشره من حرّره";
    public const string ReviewerCertifiesMessage = "المصادقة لشخص ثالث: لا يصادق على السلّم من راجعه";
    public const string PublisherMessage = "ينشر السلّم من راجعه أو من صادق عليه، ولم يحرّره";
    public const string NotDraftMessage = "تُراجَع المسودة فقط";
    public const string NotReviewedMessage = "يُصادَق على السلّم بعد مراجعته";
    public const string NotCertifiedMessage = "يُنشر السلّم بعد المصادقة عليه";
    public const string NotEditableMessage = "لا يُعدَّل سلّم منشور أو مستبدل: تُنشأ مسودة جديدة";
    public const string EmptyVersionMessage = "لا يُنشر سلّم بلا أنواع عقوبات";
    public const string UnknownRegimeMessage = "نظام الخدمة غير معروف في حزمة أنظمة الخدمة";
    public const string CapMessage = "سقف الحسم الشهري نسبة أكبر من صفر ولا تتجاوز 100";
    public const string CodeMessage = "رمز النوع مطلوب (32 حرفاً على الأكثر)";
    public const string NameMessage = "اسم العقوبة مطلوب (200 حرف على الأكثر)";
    public const string RankMessage = "رتبة العقوبة عدد من 1 فما فوق (1 الأخف)";
    public const string CategoryMessage = "فئة العقوبة غير معروفة";
    public const string SourceMessage = "المرجع القانوني ورقم المادة مطلوبان";
    public const string DeductionPairMessage = "الحسم يُحدَّد بنسبته من الأساس وعدد أشهره معاً";
    public const string DeductionCapMessage = "نسبة الحسم أكبر من صفر ولا تتجاوز سقف الحسم الشهري للسلّم";
    public const string DeductionMonthsMessage = "عدد أشهر الحسم من 1 إلى 60";
    public const string SuspensionMessage = "الوقف عن العمل يُحدَّد بأيامه (1 إلى 365) ونسبة الأجر المحفوظة خلاله من 0 إلى 100";
    public const string DismissalEffectMessage = "التسريح لا يحمل حسماً ولا وقفاً ولا حجباً";
    public const string MonthsMessage = "أشهر الحجب والمحو أعداد من 1 إلى 240";
    public const string DuplicateCodeMessage = "رمز النوع مستعمل في هذا السلّم";
    public const string DuplicateRankMessage = "الرتبة مستعملة لنوع آخر في هذا السلّم";
    public const string LowestNotModifiableMessage = "لا تُعدَّل أخف عقوبة في السلّم: تؤيَّد أو تُلغى";
    public const string SubstituteMessage = "العقوبة البديلة نوع أخف من السلّم نفسه";

    /// <summary>A deduction, a suspension or a block, or a dismissal: such a type is published only on a certified source (P-5).</summary>
    public static bool HasEffect(DisciplinarySanctionType type) =>
        type.Category == SanctionCategory.Dismissal
        || type.DeductionPercent is > 0
        || type.SuspensionDays is > 0
        || type.PromotionBlockMonths is > 0
        || type.RaiseBlockMonths is > 0;

    /// <summary>The four words the older consumers read, derived on the server from the type (P-6).</summary>
    public static ActionType ActionTypeOf(SanctionCategory category, bool hasSuspension, bool hasEffect) =>
        category == SanctionCategory.Dismissal ? ActionType.Dismissal
        : hasSuspension ? ActionType.Suspension
        : !hasEffect ? ActionType.Warning
        : ActionType.Other;

    public static ActionType ActionTypeOf(DisciplinarySanctionType type) =>
        ActionTypeOf(type.Category, type.SuspensionDays is > 0, HasEffect(type));

    /// <summary>The chain follows the category: minor, major, dismissal (P-6).</summary>
    public static string WorkflowCodeFor(SanctionCategory category) => category switch
    {
        SanctionCategory.Dismissal => DisciplinaryWorkflowRules.DismissalWorkflowCode,
        SanctionCategory.Major => DisciplinaryWorkflowRules.MajorWorkflowCode,
        _ => DisciplinaryWorkflowRules.WarningWorkflowCode
    };

    public static string? CheckCap(decimal cap) => cap is > 0 and <= 100 ? null : CapMessage;

    /// <summary>A type's own rules against its version's cap.</summary>
    public static string? CheckType(DisciplinarySanctionType type, decimal cap)
    {
        if (string.IsNullOrWhiteSpace(type.Code) || type.Code.Trim().Length > 32)
            return CodeMessage;
        if (string.IsNullOrWhiteSpace(type.NameAr) || type.NameAr.Trim().Length > 200)
            return NameMessage;
        if (type.Rank < 1)
            return RankMessage;
        if (!Enum.IsDefined(type.Category))
            return CategoryMessage;
        if (string.IsNullOrWhiteSpace(type.LegalSourceId) || string.IsNullOrWhiteSpace(type.Article)
            || type.LegalSourceId.Trim().Length > 64 || type.Article.Trim().Length > 64)
            return SourceMessage;

        if (type.Category == SanctionCategory.Dismissal
            && (type.DeductionPercent is not null || type.DeductionMonths is not null || type.SuspensionDays is not null
                || type.SuspensionPayPercent is not null || type.PromotionBlockMonths is not null || type.RaiseBlockMonths is not null))
            return DismissalEffectMessage;

        if ((type.DeductionPercent is null) != (type.DeductionMonths is null))
            return DeductionPairMessage;
        if (type.DeductionPercent is decimal percent && (percent <= 0 || percent > cap))
            return DeductionCapMessage;
        if (type.DeductionMonths is int months && months is < 1 or > 60)
            return DeductionMonthsMessage;

        if ((type.SuspensionDays is null) != (type.SuspensionPayPercent is null))
            return SuspensionMessage;
        if (type.SuspensionDays is int days && days is < 1 or > 365)
            return SuspensionMessage;
        if (type.SuspensionPayPercent is decimal kept && kept is < 0 or > 100)
            return SuspensionMessage;

        foreach (var value in new[] { type.PromotionBlockMonths, type.RaiseBlockMonths, type.ErasureMonths })
        {
            if (value is int m && m is < 1 or > 240)
                return MonthsMessage;
        }

        return null;
    }

    /// <summary>A version is edited while it is a draft, reviewed or certified; a published or superseded one never.</summary>
    public static bool IsEditable(CatalogVersionState state) =>
        state is CatalogVersionState.Draft or CatalogVersionState.Reviewed or CatalogVersionState.Certified;

    /// <summary>An edit by <paramref name="editor"/>: recorded, and a reviewed or certified draft returns to a draft with both names cleared.</summary>
    public static string? ApplyEdit(DisciplinaryCatalogVersion version, Guid editor)
    {
        if (!IsEditable(version.State))
            return NotEditableMessage;
        version.Editors = AddEditor(version.Editors, editor);
        version.State = CatalogVersionState.Draft;
        version.ReviewedBy = null;
        version.ReviewedAt = null;
        version.CertifiedBy = null;
        version.CertifiedAt = null;
        return null;
    }

    public static string? CheckReview(DisciplinaryCatalogVersion version, Guid? actor)
    {
        if (version.State != CatalogVersionState.Draft)
            return NotDraftMessage;
        if (actor is not Guid who || who == Guid.Empty || IsEditor(version, who))
            return EditorReviewsMessage;
        return version.Types.Count == 0 ? EmptyVersionMessage : null;
    }

    public static string? CheckCertify(DisciplinaryCatalogVersion version, Guid? actor)
    {
        if (version.State != CatalogVersionState.Reviewed)
            return NotReviewedMessage;
        if (actor is not Guid who || who == Guid.Empty || IsEditor(version, who))
            return EditorReviewsMessage;
        return version.ReviewedBy == who ? ReviewerCertifiesMessage : null;
    }

    public static string? CheckPublish(DisciplinaryCatalogVersion version, Guid? actor)
    {
        if (version.State != CatalogVersionState.Certified)
            return NotCertifiedMessage;
        if (actor is not Guid who || who == Guid.Empty || IsEditor(version, who))
            return EditorReviewsMessage;
        if (version.ReviewedBy != who && version.CertifiedBy != who)
            return PublisherMessage;
        return version.Types.Count == 0 ? EmptyVersionMessage : null;
    }

    /// <summary>Codes and ranks are unique in their version.</summary>
    public static string? CheckUnique(IEnumerable<DisciplinarySanctionType> others, DisciplinarySanctionType type)
    {
        foreach (var other in others)
        {
            if (other.Id == type.Id)
                continue;
            if (string.Equals(other.Code.Trim(), type.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                return DuplicateCodeMessage;
            if (other.Rank == type.Rank)
                return DuplicateRankMessage;
        }

        return null;
    }

    /// <summary>
    /// «Modified» by an appeal (P-6): a type of the same version with a lower rank; the lowest rank of the version cannot be modified. An
    /// appeal never makes a penalty heavier.
    /// </summary>
    public static string? CheckSubstitute(Guid decidedVersion, int decidedRank, int lowestRankOfVersion, DisciplinarySanctionType? substitute)
    {
        if (decidedRank <= lowestRankOfVersion)
            return LowestNotModifiableMessage;
        return substitute is not null && substitute.CatalogVersionId == decidedVersion && substitute.Rank < decidedRank
            ? null
            : SubstituteMessage;
    }

    public static IReadOnlyList<Guid> ParseEditors(string? stored) => DisciplinaryDecisionRules.ParseDeciders(stored);

    public static bool IsEditor(DisciplinaryCatalogVersion version, Guid who) => ParseEditors(version.Editors).Contains(who);

    /// <summary>The editors' list keeps up to ten ids, the earliest first (an eleventh editor's id replaces none: he is refused below).</summary>
    public static string AddEditor(string? stored, Guid editor)
    {
        var ids = ParseEditors(stored).ToList();
        if (!ids.Contains(editor))
            ids.Add(editor);
        return string.Join(',', ids.Take(10).Select(id => id.ToString("D")));
    }

    /// <summary>A list of ten editors is full: an eleventh would not be remembered, so he may not edit (the review rule would miss him).</summary>
    public static bool EditorsFull(DisciplinaryCatalogVersion version, Guid editor)
    {
        var ids = ParseEditors(version.Editors);
        return ids.Count >= 10 && !ids.Contains(editor);
    }
}
