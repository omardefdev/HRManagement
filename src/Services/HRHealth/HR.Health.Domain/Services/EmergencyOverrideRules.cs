using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Domain.Services;

/// <summary>
/// PLAN-78 (P-5, D-TBH-3): the emergency override exists for an urgent fitness recommendation only («لياقة للعمل»), on a record with no
/// active consent, with a reason; never for a retirement, a termination or a compensation, and a committee has none. It is reviewed once
/// by another clinician — never the one who used it — within its hours.
/// </summary>
public static class EmergencyOverrideRules
{
    public const int DefaultReviewHours = 72;
    public const string ConfigurationKey = "HrHealth:EmergencyOverride:ReviewHours";

    public const string FitnessOnlyMessage = "التجاوز الطارئ لتوصيات اللياقة العاجلة فقط";
    public const string MissingReasonMessage = "سبب التجاوز الطارئ مطلوب";
    public const string NoConsentMessage = "موافقة طبية سارية مطلوبة قبل إصدار التوصية";
    public const string NotClinicianMessage = "لا يراجع التجاوز إلا طبيب يحمل الدور السريري";
    public const string OwnOverrideMessage = "لا يراجع التجاوز من استعمله";
    public const string AlreadyReviewedMessage = "روجع هذا التجاوز من قبل";
    public const string MissingObjectionNoteMessage = "ملاحظة الاعتراض مطلوبة";
    public const string OverdueMark = "تجاوزت مهلة المراجعة";

    /// <summary>
    /// Whether a recommendation may be issued: with an active consent, always; without one, only by the override — a fitness
    /// recommendation with a reason. Null when it may.
    /// </summary>
    public static string? CheckIssue(bool hasActiveConsent, bool emergencyOverride, MedicalRecommendationType type, string? reason)
    {
        if (hasActiveConsent)
            return null;
        if (!emergencyOverride)
            return NoConsentMessage;
        if (type != MedicalRecommendationType.FitnessForDuty)
            return FitnessOnlyMessage;
        if (string.IsNullOrWhiteSpace(reason))
            return MissingReasonMessage;
        return null;
    }

    public static DateTime ReviewDue(DateTime usedAt, int reviewHours) =>
        usedAt.AddHours(reviewHours > 0 ? reviewHours : DefaultReviewHours);

    /// <summary>Overdue once its deadline has passed with no review: at its exact hour it is not yet overdue.</summary>
    public static bool IsOverdue(EmergencyOverride entry, DateTime utcNow) =>
        entry.ReviewedAt is null && utcNow > entry.ReviewDueAt;

    public static EmergencyOverride Use(
        MedicalRecommendation recommendation, string reason, Guid? usedBy, string? usedByName, DateTime utcNow, int reviewHours) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = recommendation.TenantId,
            RecommendationId = recommendation.Id,
            EmployeeId = recommendation.EmployeeId,
            Reason = HealthPrivacyRules.Truncate(reason.Trim(), EmergencyOverride.ReasonMaxLength)!,
            UsedBy = usedBy,
            UsedByName = HealthPrivacyRules.Truncate(usedByName, EmergencyOverride.NameMaxLength),
            UsedAt = utcNow,
            ReviewDueAt = ReviewDue(utcNow, reviewHours)
        };

    /// <summary>The review, once, by another clinician; an objection needs its note. Null when it was recorded.</summary>
    public static string? Review(
        EmergencyOverride entry, bool reviewerIsClinician, Guid? reviewer, string? reviewerName,
        EmergencyOverrideOutcome outcome, string? note, DateTime utcNow)
    {
        if (!reviewerIsClinician) return NotClinicianMessage;
        if (entry.ReviewedAt is not null) return AlreadyReviewedMessage;
        if (reviewer is null || reviewer == entry.UsedBy) return OwnOverrideMessage;
        if (outcome == EmergencyOverrideOutcome.Objected && string.IsNullOrWhiteSpace(note)) return MissingObjectionNoteMessage;

        entry.ReviewedBy = reviewer;
        entry.ReviewedByName = HealthPrivacyRules.Truncate(reviewerName, EmergencyOverride.NameMaxLength);
        entry.ReviewedAt = utcNow;
        entry.ReviewOutcome = outcome;
        entry.ReviewNote = HealthPrivacyRules.Truncate(note?.Trim(), EmergencyOverride.ReasonMaxLength);
        return null;
    }
}
