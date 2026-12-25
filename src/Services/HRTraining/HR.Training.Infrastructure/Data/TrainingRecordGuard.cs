using HR.Training.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HR.Training.Infrastructure.Data;

/// <summary>
/// PLAN-80 (P-10, G-TBH-07): no record of HR.Training is ever deleted — no entity of <c>HR.Training.Domain.Entities</c>. A course, a
/// qualification code and a provider are archived; an enrollment is cancelled with its reason; a certificate is revoked with its reason.
/// A save that deletes one throws before anything is written: no path — an action, a seeder, a consumer — can erase one. The unit
/// snapshots (<c>OrgUnitSnapshot</c>, <c>EmployeeOrgUnitSnapshot</c>) follow HR.Core and the bus's own tables are MassTransit's: they are
/// not records of the service and are outside this rule (as <c>MedicalWriteOnceGuard</c> in HR.Health).
/// </summary>
public static class TrainingRecordGuard
{
    public static void Check(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries())
        {
            if (entry.State == EntityState.Deleted && IsTrainingRecord(entry.Entity.GetType()))
                throw new InvalidOperationException(
                    $"A training record is never deleted: {entry.Entity.GetType().Name} is archived, cancelled or revoked with its reason (PLAN-80).");
        }
    }

    /// <summary>An entity of the service's records: a type of <c>HR.Training.Domain.Entities</c>.</summary>
    public static bool IsTrainingRecord(Type type) =>
        string.Equals(type.Namespace, typeof(TrainingCourse).Namespace, StringComparison.Ordinal);
}
