using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>PLAN-78 (P-5, P-12): the emergency override — the type, the reason, the reviewer, and the deadline at its exact hour.</summary>
public class Tbh078OverrideTests
{
    private static readonly DateTime Used = new(2027, 3, 10, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(MedicalRecommendationType.Retirement)]
    [InlineData(MedicalRecommendationType.Compensation)]
    [InlineData(MedicalRecommendationType.LimitedDuties)]
    [InlineData(MedicalRecommendationType.Other)]
    public void The_override_is_for_an_urgent_fitness_recommendation_only(MedicalRecommendationType type)
    {
        Assert.Equal(EmergencyOverrideRules.FitnessOnlyMessage, EmergencyOverrideRules.CheckIssue(false, true, type, "حالة عاجلة"));
        Assert.Null(EmergencyOverrideRules.CheckIssue(false, true, MedicalRecommendationType.FitnessForDuty, "حالة عاجلة"));
    }

    [Fact]
    public void No_consent_and_no_override_is_refused_and_an_override_needs_its_reason()
    {
        Assert.Equal(EmergencyOverrideRules.NoConsentMessage,
            EmergencyOverrideRules.CheckIssue(false, false, MedicalRecommendationType.FitnessForDuty, null));
        Assert.Equal(EmergencyOverrideRules.MissingReasonMessage,
            EmergencyOverrideRules.CheckIssue(false, true, MedicalRecommendationType.FitnessForDuty, "  "));
        // With an active consent no override is needed, for any type.
        Assert.Null(EmergencyOverrideRules.CheckIssue(true, false, MedicalRecommendationType.Retirement, null));
    }

    [Fact]
    public void The_review_is_due_at_its_exact_hour_and_overdue_after_it()
    {
        var recommendation = new MedicalRecommendation { EmployeeId = Guid.NewGuid() };
        var entry = EmergencyOverrideRules.Use(recommendation, "حالة عاجلة", Guid.NewGuid(), "acc-a-clinician", Used, 72);

        Assert.Equal(Used.AddHours(72), entry.ReviewDueAt);
        Assert.Equal(recommendation.Id, entry.RecommendationId);
        Assert.Equal(recommendation.EmployeeId, entry.EmployeeId);
        Assert.False(EmergencyOverrideRules.IsOverdue(entry, Used.AddHours(72)));
        Assert.True(EmergencyOverrideRules.IsOverdue(entry, Used.AddHours(72).AddTicks(1)));
        Assert.Equal(Used.AddHours(72), EmergencyOverrideRules.ReviewDue(Used, 0));
    }

    [Fact]
    public void Another_clinician_reviews_it_once_and_its_user_never_does()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        var entry = EmergencyOverrideRules.Use(new MedicalRecommendation { EmployeeId = Guid.NewGuid() }, "حالة عاجلة", user, "a", Used, 72);
        var at = Used.AddHours(10);

        Assert.Equal(EmergencyOverrideRules.OwnOverrideMessage,
            EmergencyOverrideRules.Review(entry, true, user, "a", EmergencyOverrideOutcome.Upheld, null, at));
        Assert.Equal(EmergencyOverrideRules.NotClinicianMessage,
            EmergencyOverrideRules.Review(entry, false, other, "admin", EmergencyOverrideOutcome.Upheld, null, at));
        Assert.Equal(EmergencyOverrideRules.MissingObjectionNoteMessage,
            EmergencyOverrideRules.Review(entry, true, other, "b", EmergencyOverrideOutcome.Objected, " ", at));
        Assert.Null(entry.ReviewedAt);

        Assert.Null(EmergencyOverrideRules.Review(entry, true, other, "b", EmergencyOverrideOutcome.Objected, "لا تستدعي الحالة التجاوز", at));
        Assert.Equal((other, at, EmergencyOverrideOutcome.Objected), (entry.ReviewedBy!.Value, entry.ReviewedAt!.Value, entry.ReviewOutcome!.Value));
        Assert.False(EmergencyOverrideRules.IsOverdue(entry, at.AddDays(10)));
        Assert.Equal(EmergencyOverrideRules.AlreadyReviewedMessage,
            EmergencyOverrideRules.Review(entry, true, Guid.NewGuid(), "c", EmergencyOverrideOutcome.Upheld, null, at));
    }

    [Fact]
    public async Task A_saved_review_is_never_rewritten_and_an_override_is_never_deleted()
    {
        var options = new DbContextOptionsBuilder<HealthDbContext>().UseInMemoryDatabase($"tbh078o-{Guid.NewGuid():N}").Options;
        var recommendation = new MedicalRecommendation { EmployeeId = Guid.NewGuid() };
        var entry = EmergencyOverrideRules.Use(recommendation, "حالة عاجلة", Guid.NewGuid(), "a", Used, 72);
        await using (var db = new HealthDbContext(options))
        {
            db.MedicalRecommendations.Add(recommendation);
            db.EmergencyOverrides.Add(entry);
            await db.SaveChangesAsync();
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.EmergencyOverrides.SingleAsync();
            saved.Reason = "سبب آخر";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.EmergencyOverrides.SingleAsync();
            Assert.Null(EmergencyOverrideRules.Review(saved, true, Guid.NewGuid(), "b", EmergencyOverrideOutcome.Upheld, null, Used.AddHours(1)));
            await db.SaveChangesAsync();
        }

        await using (var db = new HealthDbContext(options))
        {
            var saved = await db.EmergencyOverrides.SingleAsync();
            saved.ReviewOutcome = EmergencyOverrideOutcome.Objected;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = new HealthDbContext(options))
        {
            db.EmergencyOverrides.Remove(await db.EmergencyOverrides.SingleAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
}
