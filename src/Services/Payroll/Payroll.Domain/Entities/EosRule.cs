using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-64 (§2, D-SEP-2, D-PAY-7): the end-of-service rule of one service regime and separation type, inside a legal framework version.
/// The key is <c>(RegimeCode, SeparationTypeCode or "*")</c>; the regime is the <b>service</b> regime the separation's record
/// snapshotted (<c>law50</c>, <c>law53</c>, <c>special_banking</c>, <c>special_judiciary</c>), and a type's own rule wins over <c>*</c>.
/// No value of a rule lives in code: a separation whose regime and type have no rule in the version that governs its effective date
/// faults visibly. Every rule carries its legal source and status (<c>Interim</c> cites its STR-002 exception), as every governed value
/// of a version does.
/// </summary>
[Display(Name = "قاعدة نهاية الخدمة")]
public class EosRule : BaseEntity, ILegallySourcedValue
{
    /// <summary>The key's wildcard type: the rule of every separation type of the regime that has no rule of its own.</summary>
    public const string AnyType = "*";
    public const int CodeMaxLength = 50;
    public const int TiersMaxLength = 1000;
    public const int ArticleMaxLength = 300;

    [Required]
    [ForeignKey(nameof(PayrollConfiguration))]
    public Guid PayrollConfigurationId { get; set; }

    /// <summary>The service regime (<c>docs/syr/service-regimes.json</c>).</summary>
    [Required, MaxLength(CodeMaxLength)]
    [Display(Name = "نظام الخدمة")]
    public string RegimeCode { get; set; } = string.Empty;

    /// <summary>A separation type's name (HR.Contracts' <c>SeparationType</c>), or <see cref="AnyType"/>.</summary>
    [Required, MaxLength(CodeMaxLength)]
    [Display(Name = "نوع الإنهاء")]
    public string SeparationTypeCode { get; set; } = AnyType;

    [Display(Name = "المكافأة")]
    public EosGratuityMode GratuityMode { get; set; }

    /// <summary>The tiers, ascending by their years threshold, as JSON (<see cref="EosGratuityTiers"/>); the last tier has no threshold.</summary>
    [MaxLength(TiersMaxLength)]
    [Display(Name = "شرائح المكافأة")]
    public string GratuityTiersJson { get; set; } = "[]";

    [Display(Name = "أساس المكافأة")]
    public EosGratuityBase GratuityBase { get; set; }

    [Display(Name = "بدل الإجازات")]
    public bool LeavePayout { get; set; }

    /// <summary>D-SEP-3: the cap on the paid leave days; null = no cap, shown with the badge «بانتظار التصديق».</summary>
    [Display(Name = "سقف أيام بدل الإجازات")]
    public int? LeavePayoutMaxDays { get; set; }

    [Display(Name = "قاسم اليوم لبدل الإجازات")]
    public int LeaveDailyDivisor { get; set; }

    [Display(Name = "راتب الأيام الأخيرة")]
    public bool FinalPay { get; set; }

    [Display(Name = "المعاملة الضريبية")]
    public EosTaxTreatment TaxTreatment { get; set; }

    [Display(Name = "المستفيد")]
    public EosPayeeKind PayeeKind { get; set; }

    /// <summary>The rule's legal source: a register decision (<c>LD-…</c>) or a free citation.</summary>
    [MaxLength(LegalValueRules.LegalReferenceMaxLength)]
    [Display(Name = "المرجع القانوني")]
    public string? LegalSourceId { get; set; }

    [MaxLength(ArticleMaxLength)]
    [Display(Name = "المادة")]
    public string? Article { get; set; }

    [Display(Name = "الحالة القانونية")]
    public PayrollLegalValueStatus LegalStatus { get; set; } = PayrollLegalValueStatus.Interim;

    [MaxLength(LegalValueRules.InterimExceptionIdMaxLength)]
    [Display(Name = "الاستثناء المؤقت")]
    public string? InterimExceptionId { get; set; }

    [Display(Name = "الترتيب")]
    public int SortOrder { get; set; }

    public PayrollConfiguration PayrollConfiguration { get; set; } = null!;

    string? ILegallySourcedValue.LegalReference => LegalSourceId;

    [NotMapped]
    public IReadOnlyList<EosGratuityTier> Tiers => EosGratuityTiers.Parse(GratuityTiersJson);

    public bool IsWildcard => SeparationTypeCode == AnyType;

    public string DescribeAr() => $"قاعدة نهاية الخدمة {RegimeCode}/{SeparationTypeCode}";

    /// <summary>The rule's own content, in a fixed order, for the fingerprint (v3) and the parity checks.</summary>
    public string CanonicalKey() => string.Create(CultureInfo.InvariantCulture,
        $"{RegimeCode}|{SeparationTypeCode}");
}

/// <summary>One gratuity tier: the years up to <see cref="UpToYears"/> (null = every year beyond the previous tier) at <see cref="Rate"/>
/// months of the base per year.</summary>
public sealed record EosGratuityTier(
    [property: JsonPropertyName("upToYears")] decimal? UpToYears,
    [property: JsonPropertyName("rate")] decimal Rate);

public static class EosGratuityTiers
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<EosGratuityTier> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<EosGratuityTier>>(json, Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The tiers as the canonical JSON every writer stores (invariant numbers, the pack's property names).</summary>
    public static string Serialize(IEnumerable<EosGratuityTier> tiers) =>
        "[" + string.Join(",", tiers.Select(t => string.Create(CultureInfo.InvariantCulture,
            $"{{\"upToYears\":{(t.UpToYears is decimal y ? y.ToString("0.####", CultureInfo.InvariantCulture) : "null")},\"rate\":{t.Rate.ToString("0.####", CultureInfo.InvariantCulture)}}}"))) + "]";

    /// <summary>Null when the tiers are well formed: at least one, ascending thresholds, only the last open, rates between 0 and 12.</summary>
    public static string? Problem(IReadOnlyList<EosGratuityTier> tiers)
    {
        if (tiers.Count == 0)
            return "مكافأة متدرجة بلا شرائح";
        decimal previous = 0;
        for (var i = 0; i < tiers.Count; i++)
        {
            var tier = tiers[i];
            if (tier.Rate < 0 || tier.Rate > 12)
                return "معدل شريحة خارج المدى (0–12)";
            var last = i == tiers.Count - 1;
            if (tier.UpToYears is null && !last)
                return "شريحة مفتوحة قبل الأخيرة";
            if (tier.UpToYears is not null && last)
                return "الشريحة الأخيرة بلا حد (مفتوحة): وإلا لا تكسب الخدمة بعد آخر حد شيئاً";
            if (tier.UpToYears is decimal y)
            {
                if (y <= previous)
                    return "حدود الشرائح غير تصاعدية";
                previous = y;
            }
        }

        return null;
    }
}
