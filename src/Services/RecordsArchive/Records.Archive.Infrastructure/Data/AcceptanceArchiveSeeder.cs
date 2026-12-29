using HRManagement.ServiceDefaults.Seeding;
using HRManagement.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace Records.Archive.Infrastructure.Data;

public static class AcceptanceArchiveSeeder
{
    public static Task SeedAsync(ArchiveDbContext db, CancellationToken ct = default) =>
        AcceptanceSeedRunner.ForEachAgencyAsync(
            db,
            async (context, token) =>
            {
                await SeedSnapshotsAsync(context, token);
                await DemoArchiveSeeder.SeedAsync(context, token);
            },
            ct);

    /// <summary>PLAN-81 (P-6): the agency's units and each employee's unit, as <c>AcceptanceLogisticsSeeder</c> writes them.</summary>
    private static async Task SeedSnapshotsAsync(ArchiveDbContext db, CancellationToken ct)
    {
        var agency = AcceptanceSeedExecution.CurrentAgency
            ?? throw new InvalidOperationException("Acceptance agency context is required.");

        var units = await db.OrgUnitSnapshots.Select(o => o.Id).ToHashSetAsync(ct);
        foreach (var source in agency.OrgUnits.Where(o => !units.Contains(o.Id)))
        {
            db.OrgUnitSnapshots.Add(new OrgUnitSnapshot
            {
                Id = source.Id,
                TenantId = agency.Id,
                ParentId = source.ParentId,
                Code = source.Code,
                NameAr = source.NameAr,
                MaterializedPath = source.MaterializedPath
            });
        }

        var employees = await db.EmployeeOrgUnitSnapshots.Select(e => e.EmployeeId).ToHashSetAsync(ct);
        foreach (var employee in agency.Employees.Where(e => !employees.Contains(e.Id)))
        {
            db.EmployeeOrgUnitSnapshots.Add(new EmployeeOrgUnitSnapshot
            {
                EmployeeId = employee.Id,
                TenantId = agency.Id,
                PrimaryOrgUnitId = employee.OrgUnitId
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
