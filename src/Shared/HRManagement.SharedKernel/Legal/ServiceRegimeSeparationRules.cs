using System.Text.Json;
using System.Text.Json.Serialization;

namespace HRManagement.SharedKernel.Legal;

/// <summary>
/// SYR-009, PLAN-61 (§1): the separation types each service regime allows, read from <c>service-regimes.json</c>. The v2 format gives each
/// regime its <c>types[]</c>, and each type its notice, its approval path, its evidence, its legal source, its article and its legal
/// status. A regime that has only v1's <c>allowed_types</c> is read as v1: each type <c>ApprovedInterim</c>, sensitive for
/// <c>disciplinary</c> and <c>judicial</c>, the regime's notice on <c>resignation</c> only, the evidence of its type, no source.
/// </summary>
public static class ServiceRegimeSeparationRules
{
    public const string SeparationTypeNotAllowedMessage = "نوع إنهاء الخدمة غير مسموح لنظام الخدمة الحالي.";
    public const string RegimeRulesNotFoundMessage = "لا توجد قواعد فصل مهيأة لهذا النظام.";

    /// <summary>A rule's legal status (PLAN-61, D-SEP-1): only the owner's certification makes a rule <see cref="Certified"/>.</summary>
    public static class LegalStatus
    {
        public const string Certified = "Certified";
        public const string ApprovedInterim = "ApprovedInterim";
        public const string PendingLegalReview = "PendingLegalReview";
    }

    /// <summary>A type's approval path: <see cref="Sensitive"/> takes <c>SEPARATION-APPROVAL-SENSITIVE</c>, with compliance in it.</summary>
    public static class ApprovalPath
    {
        public const string Standard = "standard";
        public const string Sensitive = "sensitive";
    }

    /// <summary>The evidence a type requires at submission (PLAN-61, rule 4).</summary>
    public static class EvidenceKind
    {
        public const string ResignationLetter = "resignation_letter";
        public const string DecisionRef = "decision_ref";
        public const string JudgmentRef = "judgment_ref";
        public const string MedicalReportRef = "medical_report_ref";
        public const string DeathCertificate = "death_certificate";
    }

    /// <summary>One type of one regime: everything a creation, a submission and an execution judge it by.</summary>
    public sealed record SeparationTypeRule(
        string Code,
        int NoticeDays,
        string Approval,
        string? Evidence,
        string? LegalSourceId,
        string? Article,
        string Status)
    {
        public bool IsSensitive => string.Equals(Approval, ApprovalPath.Sensitive, StringComparison.OrdinalIgnoreCase);
    }

    public sealed record SeparationRule(
        string Regime,
        IReadOnlyList<string> AllowedTypes,
        int NoticeDays,
        string PensionHandoff,
        IReadOnlyList<SeparationTypeRule> Types,
        int FormatVersion)
    {
        public SeparationTypeRule? Type(string? code) =>
            string.IsNullOrWhiteSpace(code)
                ? null
                : Types.FirstOrDefault(t => string.Equals(t.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private sealed class SeparationPack
    {
        [JsonPropertyName("regimes")]
        public List<RegimeDto> Regimes { get; set; } = [];

        [JsonPropertyName("separation_rules")]
        public List<SeparationRuleDto> SeparationRules { get; set; } = [];
    }

    private sealed class RegimeDto
    {
        [JsonPropertyName("legal_regime_id")]
        public string? LegalRegimeId { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }

    private sealed class SeparationRuleDto
    {
        [JsonPropertyName("regime")]
        public string Regime { get; set; } = "";

        [JsonPropertyName("allowed_types")]
        public List<string>? AllowedTypes { get; set; }

        [JsonPropertyName("notice_days")]
        public int NoticeDays { get; set; }

        [JsonPropertyName("pension_handoff")]
        public string PensionHandoff { get; set; } = "";

        [JsonPropertyName("types")]
        public List<SeparationTypeDto>? Types { get; set; }
    }

    private sealed class SeparationTypeDto
    {
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("notice_days")]
        public int NoticeDays { get; set; }

        [JsonPropertyName("approval")]
        public string? Approval { get; set; }

        [JsonPropertyName("evidence")]
        public string? Evidence { get; set; }

        [JsonPropertyName("legal_source_id")]
        public string? LegalSourceId { get; set; }

        [JsonPropertyName("article")]
        public string? Article { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }
    }

    private static readonly Lazy<(IReadOnlyDictionary<string, SeparationRule> Rules, IReadOnlyDictionary<string, string> Names)> Pack =
        new(() => Load(ServiceRegimePack.CurrentJson));

    public static SeparationRule? GetRules(string? regimeId)
    {
        if (string.IsNullOrWhiteSpace(regimeId))
            return null;

        return Pack.Value.Rules.TryGetValue(regimeId, out var rule) ? rule : null;
    }

    /// <summary>PLAN-61: the whole rule of one type of one regime, or null when the regime does not list it.</summary>
    public static SeparationTypeRule? GetTypeRule(string? regimeId, string? separationTypeCode) =>
        GetRules(regimeId)?.Type(separationTypeCode);

    /// <summary>The regime's Arabic name from the pack's <c>regimes[]</c>; its id when the pack does not name it.</summary>
    public static string RegimeDisplayName(string? regimeId)
    {
        if (string.IsNullOrWhiteSpace(regimeId))
            return "غير مصنّف";
        return Pack.Value.Names.TryGetValue(regimeId, out var name) ? name : regimeId;
    }

    public static string? GetPensionAuthority(string? regimeId) => GetRules(regimeId)?.PensionHandoff;

    public static bool IsAllowedType(string? regimeId, string separationTypeCode) =>
        GetTypeRule(regimeId, separationTypeCode) is not null;

    public static string? ValidateSeparationType(string? regimeId, string separationTypeCode)
    {
        if (string.IsNullOrWhiteSpace(regimeId))
            return RegimeRulesNotFoundMessage;

        var rules = GetRules(regimeId);
        if (rules is null)
            return RegimeRulesNotFoundMessage;

        if (!IsAllowedType(regimeId, separationTypeCode))
            return SeparationTypeNotAllowedMessage;

        return null;
    }

    /// <summary>Maps HR.Contracts SeparationType enum name to JSON code.</summary>
    public static string ToSeparationTypeCode(string separationTypeName) =>
        separationTypeName switch
        {
            "Resignation" => "resignation",
            "Termination" => "termination",
            "EndOfContract" => "contract_end",
            "Retirement" => "retirement",
            "Medical" => "medical",
            "Judicial" => "judicial",
            "Disciplinary" => "disciplinary",
            "Death" => "death",
            _ => separationTypeName.ToLowerInvariant()
        };

    /// <summary>The evidence a type requires (rule 4); v1's types take it from here, v2's state it.</summary>
    public static string? DefaultEvidence(string code) => code.ToLowerInvariant() switch
    {
        "resignation" => EvidenceKind.ResignationLetter,
        "disciplinary" => EvidenceKind.DecisionRef,
        "judicial" => EvidenceKind.JudgmentRef,
        "medical" => EvidenceKind.MedicalReportRef,
        "death" => EvidenceKind.DeathCertificate,
        _ => null
    };

    private static bool IsSensitiveByDefault(string code) =>
        string.Equals(code, "disciplinary", StringComparison.OrdinalIgnoreCase)
        || string.Equals(code, "judicial", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// PLAN-37: the separation rules this reader can use from <paramref name="json"/> (the readiness check counts these). PLAN-61: a regime
    /// counts when it has at least one type, in either format.
    /// </summary>
    public static IReadOnlyDictionary<string, SeparationRule> Parse(string? json) => Load(json).Rules;

    private static (IReadOnlyDictionary<string, SeparationRule> Rules, IReadOnlyDictionary<string, string> Names) Load(string? json)
    {
        var rules = new Dictionary<string, SeparationRule>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // PLAN-37: one source for the pack (ServiceRegimePack); an absent pack fails readiness, it is not silent.
        if (json is null)
            return (rules, names);

        var pack = JsonSerializer.Deserialize<SeparationPack>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        if (pack is null)
            return (rules, names);

        foreach (var regime in pack.Regimes ?? [])
        {
            if (!string.IsNullOrWhiteSpace(regime.LegalRegimeId) && !string.IsNullOrWhiteSpace(regime.Name))
                names[regime.LegalRegimeId] = regime.Name;
        }

        foreach (var dto in (pack.SeparationRules ?? []).Where(r => !string.IsNullOrWhiteSpace(r.Regime)))
        {
            var rule = dto.Types is { Count: > 0 } ? FromV2(dto) : FromV1(dto);
            if (rule.Types.Count > 0)
                rules[dto.Regime] = rule;
        }

        return (rules, names);
    }

    private static SeparationRule FromV2(SeparationRuleDto dto)
    {
        var types = dto.Types!
            .Where(t => !string.IsNullOrWhiteSpace(t.Code))
            .Select(t =>
            {
                var code = t.Code!.Trim();
                // A type with no stated path takes v1's default. A path or a status the catalog does not know fails closed: the type reads
                // as not yet reviewed (refused outside Development), and an unknown path routes to the sensitive chain.
                var approval = string.IsNullOrWhiteSpace(t.Approval)
                    ? (IsSensitiveByDefault(code) ? ApprovalPath.Sensitive : ApprovalPath.Standard)
                    : KnownApproval(t.Approval);
                var status = KnownStatus(t.Status);
                if (approval is null)
                {
                    approval = ApprovalPath.Sensitive;
                    status = LegalStatus.PendingLegalReview;
                }

                return new SeparationTypeRule(
                    code,
                    Math.Max(0, t.NoticeDays),
                    approval,
                    string.IsNullOrWhiteSpace(t.Evidence) ? null : t.Evidence.Trim(),
                    string.IsNullOrWhiteSpace(t.LegalSourceId) ? null : t.LegalSourceId.Trim(),
                    string.IsNullOrWhiteSpace(t.Article) ? null : t.Article.Trim(),
                    status);
            })
            .ToList();
        var resignation = types.FirstOrDefault(t => string.Equals(t.Code, "resignation", StringComparison.OrdinalIgnoreCase));
        return new SeparationRule(
            dto.Regime, types.Select(t => t.Code).ToList(), resignation?.NoticeDays ?? 0, dto.PensionHandoff, types, FormatVersion: 2);
    }

    /// <summary><c>standard</c> or <c>sensitive</c> (any case); anything else is unknown (null).</summary>
    private static string? KnownApproval(string value) =>
        string.Equals(value.Trim(), ApprovalPath.Standard, StringComparison.OrdinalIgnoreCase) ? ApprovalPath.Standard
        : string.Equals(value.Trim(), ApprovalPath.Sensitive, StringComparison.OrdinalIgnoreCase) ? ApprovalPath.Sensitive
        : null;

    /// <summary><c>Certified</c> or <c>ApprovedInterim</c> (any case); no status, or any other value, reads as <c>PendingLegalReview</c>.</summary>
    private static string KnownStatus(string? value) =>
        string.Equals(value?.Trim(), LegalStatus.Certified, StringComparison.OrdinalIgnoreCase) ? LegalStatus.Certified
        : string.Equals(value?.Trim(), LegalStatus.ApprovedInterim, StringComparison.OrdinalIgnoreCase) ? LegalStatus.ApprovedInterim
        : LegalStatus.PendingLegalReview;

    private static SeparationRule FromV1(SeparationRuleDto dto)
    {
        var allowed = (dto.AllowedTypes ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToList();
        var types = allowed
            .Select(code => new SeparationTypeRule(
                code,
                string.Equals(code, "resignation", StringComparison.OrdinalIgnoreCase) ? Math.Max(0, dto.NoticeDays) : 0,
                IsSensitiveByDefault(code) ? ApprovalPath.Sensitive : ApprovalPath.Standard,
                DefaultEvidence(code),
                LegalSourceId: null,
                Article: null,
                LegalStatus.ApprovedInterim))
            .ToList();
        return new SeparationRule(dto.Regime, allowed, dto.NoticeDays, dto.PensionHandoff, types, FormatVersion: 1);
    }
}
