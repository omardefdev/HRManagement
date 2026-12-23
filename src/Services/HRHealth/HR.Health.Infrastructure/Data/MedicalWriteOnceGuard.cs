using HR.Health.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HR.Health.Infrastructure.Data;

/// <summary>
/// PLAN-78: the rows that are written once. A consent changes only by its one withdrawal (P-4); an emergency override only by its one
/// review (P-5); a member's presence and vote never (P-7); none is ever deleted, nor a committee report. A save
/// that breaks this throws before anything is written: no path — an action, a seeder, a consumer — can rewrite a consent.
/// </summary>
public static class MedicalWriteOnceGuard
{
    private static readonly HashSet<string> ConsentWithdrawal = new(StringComparer.Ordinal)
    {
        nameof(MedicalConsent.WithdrawnAt),
        nameof(MedicalConsent.WithdrawnBy),
        nameof(MedicalConsent.WithdrawnByName),
        nameof(MedicalConsent.WithdrawalReason),
        nameof(MedicalConsent.UpdatedAt)
    };

    private static readonly HashSet<string> OverrideReview = new(StringComparer.Ordinal)
    {
        nameof(EmergencyOverride.ReviewedBy),
        nameof(EmergencyOverride.ReviewedByName),
        nameof(EmergencyOverride.ReviewedAt),
        nameof(EmergencyOverride.ReviewOutcome),
        nameof(EmergencyOverride.ReviewNote),
        nameof(EmergencyOverride.UpdatedAt)
    };

    public static void Check(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<MedicalCommitteeAttendance>())
        {
            if (entry.State is EntityState.Deleted or EntityState.Modified)
                throw new InvalidOperationException("A member's presence and vote are written once (PLAN-78).");
        }

        foreach (var entry in tracker.Entries<MedicalCommitteeReport>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("A medical committee report is never deleted (PLAN-78).");
        }

        foreach (var entry in tracker.Entries<EmergencyOverride>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("An emergency override is never deleted (PLAN-78).");
            if (entry.State != EntityState.Modified)
                continue;

            var reviewedBefore = entry.Property(e => e.ReviewedAt).OriginalValue is not null;
            if (reviewedBefore || entry.Properties.Any(p => p.IsModified && !OverrideReview.Contains(p.Metadata.Name)))
                throw new InvalidOperationException("An emergency override changes only by its one review (PLAN-78).");
        }

        foreach (var entry in tracker.Entries<MedicalConsent>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("A medical consent is never deleted (PLAN-78).");
            if (entry.State != EntityState.Modified)
                continue;

            var changed = entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name).ToList();
            var withdrawnBefore = entry.Property(e => e.WithdrawnAt).OriginalValue is not null;
            if (withdrawnBefore || changed.Any(name => !ConsentWithdrawal.Contains(name)))
                throw new InvalidOperationException("A medical consent changes only by its one withdrawal (PLAN-78).");
        }
    }
}
