using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-79 (P-6, G-TBH-10): a health record is neither moved nor erased. The insurance card's lifecycle at each status of
/// <see cref="InsuranceCardStatus"/>, the cancellation that replaces the delete, the restore of a separation's cards, and the guard that
/// refuses the delete of every entity of the service's records.
/// </summary>
public class Tbh079RecordIntegrityTests
{
    private static readonly DateOnly Today = new(2027, 3, 10);

    private static InsuranceCard Card(InsuranceCardStatus status, bool cancelled = false, DateOnly? expiry = null) => new()
    {
        EmployeeId = Guid.NewGuid(),
        MemberNumber = "M-79",
        IssueDate = Today.AddMonths(-6),
        ExpiryDate = expiry ?? Today.AddMonths(6),
        Status = status,
        IsCancelled = cancelled,
    };

    /// <summary>Every status, read from the enum: what each lifecycle step accepts (a cancelled card accepts nothing).</summary>
    [Theory]
    //          status                         edit   activate suspend renew  revoke
    [InlineData(InsuranceCardStatus.Draft, true, true, false, false, true)]
    [InlineData(InsuranceCardStatus.Active, false, false, true, true, true)]
    [InlineData(InsuranceCardStatus.Suspended, false, true, false, false, true)]
    [InlineData(InsuranceCardStatus.Expired, false, false, false, true, false)]
    [InlineData(InsuranceCardStatus.Revoked, false, false, false, false, false)]
    public void Each_status_accepts_its_lifecycle_steps_and_a_cancelled_card_none(
        InsuranceCardStatus status, bool edit, bool activate, bool suspend, bool renew, bool revoke)
    {
        var card = Card(status);
        Assert.Equal(edit, InsuranceLifecycleRules.CanEdit(card));
        Assert.Equal(activate, InsuranceLifecycleRules.CanActivate(card));
        Assert.Equal(suspend, InsuranceLifecycleRules.CanSuspend(card));
        Assert.Equal(renew, InsuranceLifecycleRules.CanRenew(card));
        Assert.Equal(revoke, InsuranceLifecycleRules.CanRevoke(card));

        var cancelled = Card(status, cancelled: true);
        Assert.False(InsuranceLifecycleRules.CanEdit(cancelled));
        Assert.False(InsuranceLifecycleRules.CanActivate(cancelled));
        Assert.False(InsuranceLifecycleRules.CanSuspend(cancelled));
        Assert.False(InsuranceLifecycleRules.CanRenew(cancelled));
        Assert.False(InsuranceLifecycleRules.CanRevoke(cancelled));
        Assert.False(InsuranceLifecycleRules.CanMarkExpired(cancelled, Today));
    }

    [Fact]
    public void The_theory_covers_every_status_of_the_enum()
    {
        var covered = typeof(Tbh079RecordIntegrityTests).GetMethod(nameof(Each_status_accepts_its_lifecycle_steps_and_a_cancelled_card_none))!
            .GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>()
            .Select(a => (InsuranceCardStatus)a.GetData(null!).Single()[0])
            .ToHashSet();
        Assert.Equal(Enum.GetValues<InsuranceCardStatus>().ToHashSet(), covered);
    }

    [Fact]
    public void Only_an_active_card_past_its_last_day_is_marked_expired()
    {
        Assert.True(InsuranceLifecycleRules.CanMarkExpired(Card(InsuranceCardStatus.Active, expiry: Today.AddDays(-1)), Today));
        Assert.False(InsuranceLifecycleRules.CanMarkExpired(Card(InsuranceCardStatus.Active, expiry: Today), Today));
        Assert.False(InsuranceLifecycleRules.CanMarkExpired(Card(InsuranceCardStatus.Suspended, expiry: Today.AddDays(-1)), Today));
    }

    [Fact]
    public void A_suspension_needs_its_reason_and_an_activation_clears_it()
    {
        var card = Card(InsuranceCardStatus.Active);
        Assert.Equal(InsuranceLifecycleRules.SuspensionReasonRequiredMessage, InsuranceLifecycleRules.Suspend(card, "  "));
        Assert.Equal(InsuranceCardStatus.Active, card.Status);
        Assert.Null(InsuranceLifecycleRules.Suspend(card, " مراجعة العقد "));
        Assert.Equal(InsuranceCardStatus.Suspended, card.Status);
        Assert.Equal("مراجعة العقد", card.SuspensionReason);
        InsuranceLifecycleRules.Activate(card);
        Assert.Equal(InsuranceCardStatus.Active, card.Status);
        Assert.Null(card.SuspensionReason);
    }

    [Fact]
    public void A_renewal_takes_a_last_day_after_today_and_brings_an_expired_card_back()
    {
        var card = Card(InsuranceCardStatus.Expired, expiry: Today.AddDays(-3));
        Assert.Equal(InsuranceLifecycleRules.RenewalDayMessage, InsuranceLifecycleRules.Renew(card, Today, Today));
        Assert.Equal(InsuranceLifecycleRules.RenewalDayMessage, InsuranceLifecycleRules.Renew(card, null, Today));
        Assert.Equal(InsuranceCardStatus.Expired, card.Status);
        Assert.Null(InsuranceLifecycleRules.Renew(card, Today.AddYears(1), Today));
        Assert.Equal(InsuranceCardStatus.Active, card.Status);
        Assert.Equal(Today.AddYears(1), card.ExpiryDate);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  Provider A ", "provider a")]
    [InlineData("PROVIDER a", "provider a")]
    public void A_missing_provider_is_one_provider_and_spelling_does_not_split_one(string? provider, string key) =>
        Assert.Equal(key, InsuranceLifecycleRules.ProviderKey(provider));

    [Fact]
    public void A_restore_keeps_one_active_card_per_provider()
    {
        var older = Card(InsuranceCardStatus.Revoked, cancelled: true);
        older.Provider = "A";
        older.IssueDate = Today.AddYears(-1);
        var newer = Card(InsuranceCardStatus.Revoked, cancelled: true);
        newer.Provider = "a";
        var other = Card(InsuranceCardStatus.Revoked, cancelled: true);
        other.Provider = "B";
        var beside = Card(InsuranceCardStatus.Revoked, cancelled: true);
        beside.Provider = "C";

        InsuranceLifecycleRules.Restore([older, newer, other, beside], new HashSet<string>(["c"]));

        Assert.Equal(InsuranceCardStatus.Active, newer.Status);
        Assert.Equal(InsuranceCardStatus.Suspended, older.Status);
        Assert.Equal(InsuranceLifecycleRules.DuplicateSuspensionReason, older.SuspensionReason);
        Assert.Equal(InsuranceCardStatus.Active, other.Status);
        Assert.Equal(InsuranceCardStatus.Suspended, beside.Status);
        Assert.All(new[] { older, newer, other, beside }, c => Assert.False(c.IsCancelled));
    }

    [Fact]
    public void A_cancellation_needs_its_reason_and_happens_once()
    {
        var check = new PeriodicMedicalCheck { EmployeeId = Guid.NewGuid(), CheckDate = Today };
        var now = new DateTime(2027, 3, 10, 9, 0, 0, DateTimeKind.Utc);
        Assert.Equal(HealthRecordCancellation.ReasonRequiredMessage, HealthRecordCancellation.Cancel(check, " ", now));
        Assert.False(check.IsCancelled);
        Assert.Null(HealthRecordCancellation.Cancel(check, "سُجّل لموظف خطأً", now));
        Assert.True(check.IsCancelled);
        Assert.Equal(now, check.CancelledAt);
        Assert.Equal(HealthRecordCancellation.AlreadyCancelledMessage, HealthRecordCancellation.Cancel(check, "مرة ثانية", now));
        Assert.Equal("سُجّل لموظف خطأً", check.CancellationReason);
    }

    public static TheoryData<string> HealthRecordTypes() =>
        new(typeof(MedicalRecord).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(MedicalRecord).Namespace && t.IsClass && !t.IsAbstract && typeof(HRManagement.SharedKernel.Entities.BaseEntity).IsAssignableFrom(t))
            .Select(t => t.Name));

    /// <summary>Every entity of the service's records: its delete is refused before anything is written.</summary>
    [Theory]
    [MemberData(nameof(HealthRecordTypes))]
    public async Task No_health_record_is_ever_deleted(string typeName)
    {
        var type = typeof(MedicalRecord).Assembly.GetTypes().Single(t => t.Namespace == typeof(MedicalRecord).Namespace && t.Name == typeName);
        Assert.True(MedicalWriteOnceGuard.IsHealthRecord(type));
        var options = new DbContextOptionsBuilder<HealthDbContext>().UseInMemoryDatabase($"tbh079-{Guid.NewGuid():N}").Options;
        await using var db = new HealthDbContext(options);
        var entity = Activator.CreateInstance(type)!;
        db.Attach(entity);
        db.Entry(entity).State = EntityState.Deleted;
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        // PLAN-78's own rule refuses a vote's delete as a change of a row written once; every other record by PLAN-79's.
        Assert.True(refused.Message.Contains("never deleted", StringComparison.Ordinal) || refused.Message.Contains("written once", StringComparison.Ordinal),
            refused.Message);
    }

    [Fact]
    public void A_unit_snapshot_is_not_a_record_of_the_service()
    {
        Assert.False(MedicalWriteOnceGuard.IsHealthRecord(typeof(HRManagement.SharedKernel.Entities.OrgUnitSnapshot)));
        Assert.False(MedicalWriteOnceGuard.IsHealthRecord(typeof(HRManagement.SharedKernel.Entities.EmployeeOrgUnitSnapshot)));
    }
}
