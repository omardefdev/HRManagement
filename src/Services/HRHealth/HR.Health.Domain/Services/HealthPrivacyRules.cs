using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Domain.Services;

/// <summary>A consent's state in words on the record's page (PLAN-78, P-4).</summary>
public enum MedicalConsentState
{
    Active = 0,
    Expired = 1,
    Withdrawn = 2,
    NotStarted = 3
}

public static class HealthPrivacyRules
{
    public const string MissingPurposeMessage = "غرض الموافقة مطلوب";
    public const string MissingDocumentMessage = "المستند الموقّع للموافقة مطلوب";
    public const string LastDayInPastMessage = "آخر يوم للموافقة لا يسبق اليوم";
    public const string LastDayTooFarMessage = "مدة الموافقة عشر سنوات على الأكثر";
    public const string MissingWithdrawalReasonMessage = "سبب سحب الموافقة مطلوب";
    public const string NotActiveMessage = "لا تُسحب إلا موافقة سارية";
    public const string CancelledRecordMessage = "السجل ملغى";

    /// <summary>The consent form's default validity, and its longest (as before PLAN-78).</summary>
    public const int DefaultValidityYears = 1;
    public const int MaxValidityYears = 10;

    /// <summary>
    /// PLAN-78 (P-4): a consent has started, has not passed its end and is not withdrawn. Its end is exclusive: the start of the day after
    /// its last day. A carried-over consent with no end stays active until it is withdrawn.
    /// </summary>
    public static MedicalConsentState StateOf(MedicalConsent consent, DateTime utcNow)
    {
        if (consent.WithdrawnAt.HasValue) return MedicalConsentState.Withdrawn;
        if (consent.GivenAt > utcNow) return MedicalConsentState.NotStarted;
        if (consent.ExpiresAt.HasValue && consent.ExpiresAt.Value <= utcNow) return MedicalConsentState.Expired;
        return MedicalConsentState.Active;
    }

    public static bool IsActive(MedicalConsent consent, DateTime utcNow) =>
        !string.IsNullOrWhiteSpace(consent.Purpose) && StateOf(consent, utcNow) == MedicalConsentState.Active;

    /// <summary>
    /// PLAN-78 (P-4): a record that is not cancelled has an active consent when one of its consents is active. Several may be active at once.
    /// </summary>
    public static bool HasActiveConsent(MedicalRecord record, IEnumerable<MedicalConsent> consents, DateTime utcNow) =>
        !record.IsCancelled && consents.Any(c => c.MedicalRecordId == record.Id && IsActive(c, utcNow));

    public static string StateText(MedicalConsentState state) => state switch
    {
        MedicalConsentState.Active => "سارية",
        MedicalConsentState.Expired => "منتهية",
        MedicalConsentState.Withdrawn => "مسحوبة",
        _ => "لم تبدأ بعد"
    };

    /// <summary>The form's default last day: a year from today.</summary>
    public static DateOnly DefaultLastDay(DateOnly today) => today.AddYears(DefaultValidityYears);

    /// <summary>The consent form's rules: a purpose, a last day from today to ten years ahead, and the signed document.</summary>
    public static string? CheckConsentInput(string? purpose, DateOnly? lastDay, Guid? documentFileId, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(purpose)) return MissingPurposeMessage;
        if (documentFileId is null || documentFileId == Guid.Empty) return MissingDocumentMessage;
        var day = lastDay ?? DefaultLastDay(today);
        if (day < today) return LastDayInPastMessage;
        if (day > today.AddYears(MaxValidityYears)) return LastDayTooFarMessage;
        return null;
    }

    /// <summary>The exclusive end of a last day in <paramref name="zone"/> (Damascus's calendar), in UTC.</summary>
    public static DateTime EndOf(DateOnly lastDay, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), zone);

    /// <summary>The last day of a consent's end, shown on the page (the day before its exclusive end, in <paramref name="zone"/>).</summary>
    public static DateOnly? LastDayOf(MedicalConsent consent, TimeZoneInfo zone) =>
        consent.ExpiresAt is DateTime end
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(end, DateTimeKind.Utc).AddTicks(-1), zone))
            : null;

    /// <summary>A consent recorded on the record's page, at <paramref name="utcNow"/>.</summary>
    public static MedicalConsent NewConsent(
        MedicalRecord record, string purpose, DateOnly lastDay, Guid documentFileId, Guid? recordedBy, string? recordedByName,
        DateTime utcNow, TimeZoneInfo zone) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = record.TenantId,
            MedicalRecordId = record.Id,
            Purpose = Truncate(purpose.Trim(), MedicalConsent.PurposeMaxLength)!,
            GivenAt = utcNow,
            ExpiresAt = EndOf(lastDay, zone),
            DocumentFileId = documentFileId,
            Origin = MedicalConsentOrigin.Recorded,
            RecordedBy = recordedBy,
            RecordedByName = Truncate(recordedByName, MedicalConsent.NameMaxLength)
        };

    /// <summary>The one change of a consent: its withdrawal, while it is active, with a reason.</summary>
    public static string? Withdraw(MedicalConsent consent, string? reason, Guid? by, string? byName, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(reason)) return MissingWithdrawalReasonMessage;
        if (!IsActive(consent, utcNow)) return NotActiveMessage;
        consent.WithdrawnAt = utcNow;
        consent.WithdrawnBy = by;
        consent.WithdrawnByName = Truncate(byName, MedicalConsent.NameMaxLength);
        consent.WithdrawalReason = Truncate(reason.Trim(), MedicalConsent.ReasonMaxLength);
        return null;
    }

    public static void SoftCancel(MedicalRecord record, string? reason)
    {
        record.IsCancelled = true;
        record.CancelledAt = DateTime.UtcNow;
        record.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء السجل الطبي" : Truncate(reason.Trim(), 500);
    }

    /// <summary>GOV-001 ret-medical = 3650 days — purge only after retention + soft-cancel.</summary>
    public static bool CanPurgeAfterRetention(MedicalRecord record, DateTime? utcNow = null)
    {
        if (!record.IsCancelled || !record.CancelledAt.HasValue) return false;
        var now = utcNow ?? DateTime.UtcNow;
        return record.CancelledAt.Value.AddDays(3650) <= now;
    }

    public static string? Truncate(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];
}
