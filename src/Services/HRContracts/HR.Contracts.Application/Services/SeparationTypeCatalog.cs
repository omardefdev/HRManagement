using System.Globalization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Legal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static HRManagement.SharedKernel.Legal.ServiceRegimeSeparationRules;

namespace HR.Contracts.Application.Services;

/// <summary>Where a check runs (PLAN-61, §1): each point judges the rules that apply there.</summary>
public enum SeparationCheckPoint
{
    /// <summary>A person's form (<c>Step1</c>, <c>Create</c>): the type, its legal status and its notice.</summary>
    Creation,

    /// <summary>An inbound source's Draft: the type and its legal status; HR meets the notice at the submission.</summary>
    InboundCreation,

    /// <summary>A Draft's edit: as a creation, against the record's own creation date.</summary>
    Edit,

    /// <summary>The submission: all of it, the evidence included.</summary>
    Submission,

    /// <summary>The execution: the type and its legal status again (the regime may have changed).</summary>
    Execution
}

/// <summary>A record's evidence as a check reads it: the reference, its date, and the reason for a notice shorter than the type's.</summary>
public sealed record SeparationEvidence(string? Reference, DateOnly? Date, string? NoticeExceptionReason)
{
    public static SeparationEvidence None { get; } = new(null, null, null);
}

/// <summary>A check's answer: the regime and the type's rule, or one Arabic message and its kind.</summary>
public sealed record SeparationCatalogResult(
    bool Success,
    string? Error,
    SeparationRefusalKind Kind,
    string? RegimeId,
    SeparationTypeRule? Rule,
    bool NoticeShortened)
{
    public static SeparationCatalogResult Refused(SeparationRefusalKind kind, string message, string? regimeId = null, SeparationTypeRule? rule = null) =>
        new(false, message, kind, regimeId, rule, false);
}

/// <summary>One type a regime allows, as the screens and the types endpoint show it.</summary>
public sealed record AllowedSeparationType(
    SeparationType Type,
    string Code,
    string Name,
    int NoticeDays,
    bool Sensitive,
    string? Evidence,
    string? EvidenceLabel,
    string LegalStatus,
    string LegalStatusLabel,
    string? LegalSourceId,
    string SourceLabel,
    string ArticleLabel);

public sealed record AllowedSeparationTypes(bool Success, string? Error, string? RegimeId, string? RegimeName, IReadOnlyList<AllowedSeparationType> Types);

/// <summary>
/// PLAN-61 (§1, G-SEP-02's legal part): the separation types of the employee's service regime, from the legal pack's v2 catalog, checked
/// where a record is born, again at its edit, at its submission with its evidence, and at its execution. HR.Core's answer is the regime;
/// no answer, or no classified regime, refuses (D-S2S-4). No article and no source is invented: a rule without them says it waits for its
/// certification.
/// </summary>
public sealed class SeparationTypeCatalog(
    IHrCoreActiveRegimeClient regimes,
    IOptions<SeparationOptions> options,
    ILogger<SeparationTypeCatalog> logger)
{
    public const string RegimeUnverifiedMessage = "تعذّر التحقق من نظام خدمة الموظف — لم يُنفَّذ الإجراء.";
    public const string PendingLegalReviewMessage = "النوع بانتظار التصديق القانوني.";
    public const string NoticeExceptionTooShortMessage = "سبب استثناء مهلة الإشعار لا يقل عن 20 حرفاً.";
    public const string DeathDateMismatchMessage = "تاريخ النفاذ في الوفاة هو تاريخ الوفاة المثبت في شهادتها.";
    public const string InterimBadge = "اعتماد مؤقت — بانتظار التصديق القانوني";
    public const string ArticlePending = "المادة: بانتظار التصديق";
    public const string SourcePending = "المرجع: بانتظار التصديق";
    public const int MinimumReasonLength = 20;

    /// <summary>Rule 1: «نوع الإنهاء (X) غير مسموح لنظام الخدمة (Y).», with the Arabic names.</summary>
    public static string TypeNotAllowedMessage(SeparationType type, string? regimeId) =>
        $"نوع الإنهاء ({SeparationApprovalService.TypeLabel(type)}) غير مسموح لنظام الخدمة ({RegimeDisplayName(regimeId)}).";

    /// <summary>Rule 3: the notice is judged on Damascus's dates, from the record's creation date.</summary>
    public static string NoticeTooShortMessage(SeparationType type, int noticeDays, DateOnly earliest) =>
        $"مهلة الإشعار لنوع الإنهاء ({SeparationApprovalService.TypeLabel(type)}) {noticeDays} يوماً: لا يسبق تاريخ النفاذ " +
        $"{earliest.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} بتوقيت دمشق، إلا بسبب استثناء لا يقل عن {MinimumReasonLength} حرفاً.";

    /// <summary>Rule 4: the evidence each type requires at the submission.</summary>
    public static string EvidenceMissingMessage(string evidence) => evidence switch
    {
        EvidenceKind.ResignationLetter => "مرجع كتاب الاستقالة مطلوب عند التقديم.",
        EvidenceKind.DecisionRef => "مرجع القرار التأديبي مطلوب عند التقديم.",
        EvidenceKind.JudgmentRef => "مرجع الحكم القضائي مطلوب عند التقديم.",
        EvidenceKind.MedicalReportRef => "مرجع تقرير اللجنة الطبية مطلوب عند التقديم.",
        EvidenceKind.DeathCertificate => "رقم شهادة الوفاة وتاريخها مطلوبان عند التقديم.",
        _ => "دليل نوع الإنهاء مطلوب عند التقديم."
    };

    public static string? EvidenceLabel(string? evidence) => evidence switch
    {
        EvidenceKind.ResignationLetter => "مرجع كتاب الاستقالة",
        EvidenceKind.DecisionRef => "مرجع القرار التأديبي",
        EvidenceKind.JudgmentRef => "مرجع الحكم القضائي",
        EvidenceKind.MedicalReportRef => "مرجع تقرير اللجنة الطبية",
        EvidenceKind.DeathCertificate => "رقم شهادة الوفاة",
        null => null,
        _ => "مرجع الدليل"
    };

    public static string LegalStatusLabel(string? status) => status switch
    {
        LegalStatus.Certified => "مصدّق",
        LegalStatus.ApprovedInterim => InterimBadge,
        LegalStatus.PendingLegalReview => "بانتظار المراجعة القانونية",
        _ => "غير محدد"
    };

    public static string ArticleLabel(string? article) => string.IsNullOrWhiteSpace(article) ? ArticlePending : $"المادة: {article}";

    public static string SourceLabel(string? legalSourceId) =>
        string.IsNullOrWhiteSpace(legalSourceId) ? SourcePending : $"المرجع: {legalSourceId}";

    /// <summary>The employee's active regime from HR.Core (its newest open employment record). No answer and no regime both refuse.</summary>
    public async Task<(string? RegimeId, SeparationRefusalKind Kind)> ResolveRegimeAsync(Guid employeeId, CancellationToken ct)
    {
        try
        {
            var found = await regimes.GetActiveRegimesAsync([employeeId], ct);
            // Only the employee's own row counts: an answer about anyone else is no answer (fail closed).
            if (found.Any() && found.All(r => r.EmployeeId != employeeId))
                return (null, SeparationRefusalKind.Unverified);
            var regime = found.FirstOrDefault(r => r.EmployeeId == employeeId)?.LegalRegimeId;
            return string.IsNullOrWhiteSpace(regime)
                ? (null, SeparationRefusalKind.NoRegime)
                : (regime.Trim(), SeparationRefusalKind.None);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The service regime of employee {EmployeeId} could not be read from HR.Core; the separation is refused.", employeeId);
            return (null, SeparationRefusalKind.Unverified);
        }
    }

    /// <summary>The types the employee's regime allows, each with its notice, its evidence and its legal status (the types endpoint).</summary>
    public async Task<AllowedSeparationTypes> GetAllowedTypesAsync(Guid employeeId, CancellationToken ct = default)
    {
        var (regimeId, _) = await ResolveRegimeAsync(employeeId, ct);
        if (regimeId is null)
            return new AllowedSeparationTypes(false, RegimeUnverifiedMessage, null, null, []);

        var rules = GetRules(regimeId);
        if (rules is null)
            return new AllowedSeparationTypes(false, RegimeRulesNotFoundMessage, regimeId, RegimeDisplayName(regimeId), []);

        var allowPending = options.Value.LegalCatalog.AllowPendingLegalReview;
        var types = Enum.GetValues<SeparationType>()
            .Select(type => (type, rule: rules.Type(ToSeparationTypeCode(type.ToString()))))
            .Where(x => x.rule is not null && (allowPending || !IsPending(x.rule)))
            .Select(x => new AllowedSeparationType(
                x.type,
                x.rule!.Code,
                SeparationApprovalService.TypeLabel(x.type),
                x.rule.NoticeDays,
                x.rule.IsSensitive,
                x.rule.Evidence,
                EvidenceLabel(x.rule.Evidence),
                x.rule.Status,
                LegalStatusLabel(x.rule.Status),
                x.rule.LegalSourceId,
                SourceLabel(x.rule.LegalSourceId),
                ArticleLabel(x.rule.Article)))
            .ToList();
        return new AllowedSeparationTypes(true, null, regimeId, RegimeDisplayName(regimeId), types);
    }

    /// <summary>The check at one point: HR.Core's regime, then <see cref="Judge"/>.</summary>
    public async Task<SeparationCatalogResult> ValidateAsync(
        Guid employeeId,
        SeparationType type,
        DateOnly effectiveDate,
        DateOnly requestDate,
        SeparationEvidence evidence,
        SeparationCheckPoint origin,
        CancellationToken ct = default)
    {
        var (regimeId, kind) = await ResolveRegimeAsync(employeeId, ct);
        if (regimeId is null)
            return SeparationCatalogResult.Refused(kind, RegimeUnverifiedMessage);

        return Judge(regimeId, type, effectiveDate, requestDate, evidence, origin, options.Value.LegalCatalog.AllowPendingLegalReview);
    }

    /// <summary>
    /// The six rules on a known regime. Rule 1: the regime lists the type. Rule 2: a rule <c>PendingLegalReview</c> passes only where the
    /// setting allows it. Rule 3 (creation, edit, submission): the effective date is on or after the request date plus the type's notice,
    /// both Damascus dates; a shorter one needs a reason of 20 characters or more, and then takes the sensitive chain. Rule 4 (submission):
    /// the type's evidence. Rule 5 is the screens' (no invented article). Rule 6 (no regime) is <see cref="ValidateAsync"/>'s.
    /// </summary>
    public static SeparationCatalogResult Judge(
        string regimeId,
        SeparationType type,
        DateOnly effectiveDate,
        DateOnly requestDate,
        SeparationEvidence evidence,
        SeparationCheckPoint origin,
        bool allowPendingLegalReview) =>
        Judge(GetRules(regimeId), regimeId, type, effectiveDate, requestDate, evidence, origin, allowPendingLegalReview);

    /// <summary>The same rules on a regime's rule given here (a pack other than the shipped one, in a test).</summary>
    public static SeparationCatalogResult Judge(
        SeparationRule? rules,
        string regimeId,
        SeparationType type,
        DateOnly effectiveDate,
        DateOnly requestDate,
        SeparationEvidence evidence,
        SeparationCheckPoint origin,
        bool allowPendingLegalReview)
    {
        if (rules is null)
            return SeparationCatalogResult.Refused(SeparationRefusalKind.NoRegime, RegimeRulesNotFoundMessage, regimeId);

        var rule = rules.Type(ToSeparationTypeCode(type.ToString()));
        if (rule is null)
            return SeparationCatalogResult.Refused(SeparationRefusalKind.TypeNotAllowed, TypeNotAllowedMessage(type, regimeId), regimeId);

        if (IsPending(rule) && !allowPendingLegalReview)
            return SeparationCatalogResult.Refused(SeparationRefusalKind.PendingLegalReview, PendingLegalReviewMessage, regimeId, rule);

        var shortened = false;
        if ((origin is SeparationCheckPoint.Creation or SeparationCheckPoint.Edit or SeparationCheckPoint.Submission) && rule.NoticeDays > 0)
        {
            var earliest = requestDate.AddDays(rule.NoticeDays);
            if (effectiveDate < earliest)
            {
                var reason = evidence.NoticeExceptionReason?.Trim();
                if (string.IsNullOrEmpty(reason))
                    return SeparationCatalogResult.Refused(
                        SeparationRefusalKind.NoticeTooShort, NoticeTooShortMessage(type, rule.NoticeDays, earliest), regimeId, rule);
                if (reason.Length < MinimumReasonLength)
                    return SeparationCatalogResult.Refused(SeparationRefusalKind.NoticeTooShort, NoticeExceptionTooShortMessage, regimeId, rule);
                shortened = true;
            }
        }

        if (origin == SeparationCheckPoint.Submission && rule.Evidence is { } required)
        {
            if (string.IsNullOrWhiteSpace(evidence.Reference)
                || (required == EvidenceKind.DeathCertificate && evidence.Date is null))
                return SeparationCatalogResult.Refused(SeparationRefusalKind.EvidenceMissing, EvidenceMissingMessage(required), regimeId, rule);
            if (required == EvidenceKind.DeathCertificate && evidence.Date != effectiveDate)
                return SeparationCatalogResult.Refused(SeparationRefusalKind.EvidenceMissing, DeathDateMismatchMessage, regimeId, rule);
        }

        return new SeparationCatalogResult(true, null, SeparationRefusalKind.None, regimeId, rule, shortened);
    }

    private static bool IsPending(SeparationTypeRule rule) =>
        string.Equals(rule.Status, LegalStatus.PendingLegalReview, StringComparison.OrdinalIgnoreCase);
}
