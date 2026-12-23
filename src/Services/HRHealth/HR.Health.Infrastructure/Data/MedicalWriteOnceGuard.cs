using HR.Health.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HR.Health.Infrastructure.Data;

/// <summary>
/// PLAN-78: the rows that are written once. A consent changes only by its one withdrawal (P-4), and nothing of it is ever deleted. A save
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

    public static void Check(ChangeTracker tracker)
    {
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
