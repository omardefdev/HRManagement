using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-78 (P-4, P-12): a consent is a dated record — before its start, on its last day and the day after, withdrawn, carried over,
/// several at once, and a cancelled record — and nothing of a saved consent changes but its one withdrawal.
/// </summary>
public class Tbh078ConsentTests
{
    private static readonly TimeZoneInfo Damascus = TimeZoneInfo.FindSystemTimeZoneById("Asia/Damascus");
    private static readonly DateTime Recorded = new(2027, 3, 10, 8, 0, 0, DateTimeKind.Utc);

    private static MedicalConsent Recorded1(MedicalRecord record, DateOnly lastDay) =>
        HealthPrivacyRules.NewConsent(record, "متابعة اللياقة", lastDay, Guid.NewGuid(), Guid.NewGuid(), "acc-a-clinician", Recorded, Damascus);

    [Fact]
    public void A_consent_starts_when_it_is_recorded_and_ends_after_its_last_day_in_Damascus()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var lastDay = new DateOnly(2027, 6, 30);
        var consent = Recorded1(record, lastDay);

        Assert.Equal(Recorded, consent.GivenAt);
        Assert.Equal(MedicalConsentOrigin.Recorded, consent.Origin);
        Assert.Equal(lastDay, HealthPrivacyRules.LastDayOf(consent, Damascus));
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [consent], Recorded.AddTicks(-1)));
        Assert.Equal(MedicalConsentState.NotStarted, HealthPrivacyRules.StateOf(consent, Recorded.AddMinutes(-1)));
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [consent], Recorded));

        // On its last day, to its last instant in Damascus, it is active; the day after it is not.
        var lastDayEvening = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2027, 6, 30, 23, 59, 59), Damascus);
        var dayAfter = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2027, 7, 1, 0, 0, 0), Damascus);
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [consent], lastDayEvening));
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [consent], dayAfter));
        Assert.Equal(MedicalConsentState.Expired, HealthPrivacyRules.StateOf(consent, dayAfter));
        Assert.Equal("منتهية", HealthPrivacyRules.StateText(HealthPrivacyRules.StateOf(consent, dayAfter)));
    }

    [Fact]
    public void A_withdrawn_consent_is_not_active_and_is_withdrawn_once_with_a_reason()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var consent = Recorded1(record, new DateOnly(2028, 3, 10));
        var at = Recorded.AddDays(3);

        Assert.Equal(HealthPrivacyRules.MissingWithdrawalReasonMessage, HealthPrivacyRules.Withdraw(consent, " ", null, null, at));
        Assert.Null(consent.WithdrawnAt);
        Assert.Null(HealthPrivacyRules.Withdraw(consent, "طلب الموظف", Guid.NewGuid(), "acc-a-clinician", at));
        Assert.Equal(at, consent.WithdrawnAt);
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [consent], at));
        Assert.Equal("مسحوبة", HealthPrivacyRules.StateText(HealthPrivacyRules.StateOf(consent, at)));
        Assert.Equal(HealthPrivacyRules.NotActiveMessage, HealthPrivacyRules.Withdraw(consent, "مرة ثانية", null, null, at.AddDays(1)));
        Assert.Equal("طلب الموظف", consent.WithdrawalReason);
    }

    [Fact]
    public void A_carried_over_consent_with_no_expiry_stays_active_until_it_is_withdrawn()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var carried = new MedicalConsent
        {
            MedicalRecordId = record.Id,
            Purpose = "فحص طبي دوري",
            GivenAt = Recorded.AddYears(-3),
            Origin = MedicalConsentOrigin.CarriedOver,
            Reference = MedicalConsent.CarriedOverReference
        };
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [carried], Recorded.AddYears(5)));
        Assert.Null(HealthPrivacyRules.LastDayOf(carried, Damascus));

        carried.ExpiresAt = Recorded.AddDays(-1);
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [carried], Recorded));
    }

    [Fact]
    public void Several_consents_may_be_active_at_once_and_one_active_is_enough()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var expired = Recorded1(record, new DateOnly(2027, 3, 20));
        var first = Recorded1(record, new DateOnly(2028, 1, 1));
        var second = Recorded1(record, new DateOnly(2029, 1, 1));
        var at = new DateTime(2027, 6, 1, 9, 0, 0, DateTimeKind.Utc);

        Assert.True(HealthPrivacyRules.IsActive(first, at));
        Assert.True(HealthPrivacyRules.IsActive(second, at));
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [expired, first, second], at));
        Assert.Null(HealthPrivacyRules.Withdraw(first, "سحب الأولى", null, null, at));
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [expired, first, second], at));

        // Another record's consent is not this record's.
        var other = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        Assert.False(HealthPrivacyRules.HasActiveConsent(other, [second], at));
    }

    [Fact]
    public void A_cancelled_record_has_no_active_consent()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var consent = Recorded1(record, new DateOnly(2028, 3, 10));
        HealthPrivacyRules.SoftCancel(record, "اختبار");
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [consent], Recorded.AddDays(1)));
    }

    [Theory]
    [InlineData(null, "2027-06-01", true, HealthPrivacyRules.MissingPurposeMessage)]
    [InlineData("متابعة", "2027-06-01", false, HealthPrivacyRules.MissingDocumentMessage)]
    [InlineData("متابعة", "2027-03-09", true, HealthPrivacyRules.LastDayInPastMessage)]
    [InlineData("متابعة", "2037-03-11", true, HealthPrivacyRules.LastDayTooFarMessage)]
    [InlineData("متابعة", "2037-03-10", true, null)]
    [InlineData("متابعة", "2027-03-10", true, null)]
    public void The_consent_form_needs_a_purpose_a_last_day_within_ten_years_and_its_signed_document(
        string? purpose, string lastDay, bool document, string? expected)
    {
        var today = new DateOnly(2027, 3, 10);
        Assert.Equal(expected, HealthPrivacyRules.CheckConsentInput(purpose, DateOnly.Parse(lastDay), document ? Guid.NewGuid() : null, today));
        Assert.Equal(new DateOnly(2028, 3, 10), HealthPrivacyRules.DefaultLastDay(today));
    }

    [Fact]
    public async Task A_saved_consent_changes_only_by_its_one_withdrawal_and_is_never_deleted()
    {
        var options = new DbContextOptionsBuilder<HealthDbContext>().UseInMemoryDatabase($"tbh078-{Guid.NewGuid():N}").Options;
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        var consent = Recorded1(record, new DateOnly(2028, 3, 10));
        await using (var db = new HealthDbContext(options))
        {
            db.MedicalRecords.Add(record);
            db.MedicalConsents.Add(consent);
            await db.SaveChangesAsync();
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.MedicalConsents.SingleAsync();
            saved.Purpose = "غرض آخر";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.MedicalConsents.SingleAsync();
            saved.ExpiresAt = saved.ExpiresAt!.Value.AddYears(5);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.MedicalConsents.SingleAsync();
            Assert.Null(HealthPrivacyRules.Withdraw(saved, "طلب الموظف", null, "acc-a-clinician", Recorded.AddDays(1)));
            await db.SaveChangesAsync();
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.MedicalConsents.SingleAsync();
            saved.WithdrawalReason = "سبب معدَّل";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = new HealthDbContext(options))
        {
            db.MedicalConsents.Remove(await db.MedicalConsents.SingleAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            Assert.Equal("طلب الموظف", (await db.MedicalConsents.AsNoTracking().SingleAsync()).WithdrawalReason);
        }
    }
}
