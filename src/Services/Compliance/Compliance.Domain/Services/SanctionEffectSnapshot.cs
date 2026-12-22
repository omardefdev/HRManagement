using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Compliance.Domain.Entities;
using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

/// <summary>
/// PLAN-76 (P-6): a sanction's effect, frozen on the decision when it is submitted (and a substitute's on an appeal that modifies it): the
/// type's code, name, rank and category, its legal source and article, the lab mark, every parameter, the version's cap and its lowest rank.
/// Never read from the live catalogue again, and never changed after; a rejected decision submitted again freezes again.
/// </summary>
public sealed record SanctionEffectSnapshot
{
    public Guid VersionId { get; init; }
    public int VersionNumber { get; init; }
    public string LegalRegimeId { get; init; } = string.Empty;
    public Guid TypeId { get; init; }
    public string Code { get; init; } = string.Empty;
    public string NameAr { get; init; } = string.Empty;
    public int Rank { get; init; }
    public int LowestRank { get; init; }
    public SanctionCategory Category { get; init; }
    public string LegalSourceId { get; init; } = string.Empty;
    public string Article { get; init; } = string.Empty;
    public bool IsLab { get; init; }
    public decimal? DeductionPercent { get; init; }
    public int? DeductionMonths { get; init; }
    public int? SuspensionDays { get; init; }
    public decimal? SuspensionPayPercent { get; init; }
    public int? PromotionBlockMonths { get; init; }
    public int? RaiseBlockMonths { get; init; }
    public int? ErasureMonths { get; init; }
    public decimal MonthlyCapPercent { get; init; }

    /// <summary>The longest frozen text: well under the column's 4000 characters.</summary>
    public const int MaxJsonLength = 4000;

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static SanctionEffectSnapshot Of(DisciplinaryCatalogVersion version, DisciplinarySanctionType type) => new()
    {
        VersionId = version.Id,
        VersionNumber = version.Number,
        LegalRegimeId = version.LegalRegimeId,
        TypeId = type.Id,
        Code = type.Code,
        NameAr = type.NameAr,
        Rank = type.Rank,
        LowestRank = version.Types.Count == 0 ? type.Rank : version.Types.Min(t => t.Rank),
        Category = type.Category,
        LegalSourceId = type.LegalSourceId,
        Article = type.Article,
        IsLab = version.IsLab,
        DeductionPercent = type.DeductionPercent,
        DeductionMonths = type.DeductionMonths,
        SuspensionDays = type.SuspensionDays,
        SuspensionPayPercent = type.SuspensionPayPercent,
        PromotionBlockMonths = type.PromotionBlockMonths,
        RaiseBlockMonths = type.RaiseBlockMonths,
        ErasureMonths = type.ErasureMonths,
        MonthlyCapPercent = version.MonthlyDeductionCapPercent
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SanctionEffectSnapshot? FromJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<SanctionEffectSnapshot>(json, Json);

    public bool HasSuspension => SuspensionDays is > 0;

    public bool HasEffect =>
        Category == SanctionCategory.Dismissal || DeductionPercent is > 0 || HasSuspension || PromotionBlockMonths is > 0 || RaiseBlockMonths is > 0;

    public ActionType ActionType => SanctionCatalogRules.ActionTypeOf(Category, HasSuspension, HasEffect);

    /// <summary>The legal reference as a person reads it: the register's id and the article.</summary>
    public string LegalReference => $"{LegalSourceId} — المادة {Article}";

    /// <summary>The effect in words, for the approvers and the decision's page.</summary>
    public string EffectInWords()
    {
        var parts = new List<string>();
        if (DeductionPercent is decimal percent && DeductionMonths is int months)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"حسم {percent:0.##} ٪ من الراتب الأساسي شهرياً لمدة {months} شهر (السقف {MonthlyCapPercent:0.##} ٪)"));
        if (SuspensionDays is int days)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"وقف عن العمل {days} يوماً بأجر محفوظ {SuspensionPayPercent ?? 0:0.##} ٪"));
        if (PromotionBlockMonths is int promotion)
            parts.Add($"حجب الترفيع {promotion} شهراً");
        if (RaiseBlockMonths is int raise)
            parts.Add($"حجب الزيادة {raise} شهراً");
        if (Category == SanctionCategory.Dismissal)
            parts.Add("تسريح تأديبي: يُفتح إنهاء الخدمة");
        if (parts.Count == 0)
            parts.Add("بلا أثر مالي أو وظيفي");
        parts.Add(ErasureMonths is int erasure ? $"يُمحى بعد {erasure} شهراً" : "لا يُمحى");
        return string.Join("؛ ", parts);
    }
}
