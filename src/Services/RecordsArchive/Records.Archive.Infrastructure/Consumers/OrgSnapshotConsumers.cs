using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>PLAN-81 (P-6): the unit an employee starts in, kept in the archive's own snapshot — who may see his items goes by it.</summary>
public class EmployeeCreatedConsumer(ArchiveDbContext db) : IConsumer<IEmployeeCreated>
{
    public async Task Consume(ConsumeContext<IEmployeeCreated> context)
    {
        var m = context.Message;
        await EmployeeUnitSnapshots.SetAsync(db, m.EmployeeId, m.PrimaryOrgUnitId, m.TenantId, context.CancellationToken);
    }
}

/// <summary>PLAN-81 (P-6): a transfer moves the employee's present unit; the unit an item kept at its archiving stays.</summary>
public class TransferExecutedConsumer(ArchiveDbContext db) : IConsumer<ITransferExecuted>
{
    public async Task Consume(ConsumeContext<ITransferExecuted> context)
    {
        var m = context.Message;
        await EmployeeUnitSnapshots.SetAsync(db, m.EmployeeId, m.ToOrgUnitId, m.TenantId, context.CancellationToken);
    }
}

/// <summary>PLAN-81 (P-6): the agency's units as HR.Core changes them (and publishes them all at its start).</summary>
public class OrgUnitChangedConsumer(ArchiveDbContext db) : IConsumer<IOrgUnitChanged>
{
    public async Task Consume(ConsumeContext<IOrgUnitChanged> context)
    {
        var m = context.Message;
        var snapshot = await db.OrgUnitSnapshots.FindAsync([m.OrgUnitId], context.CancellationToken);

        if (m.IsDeleted)
        {
            if (snapshot is not null)
                db.OrgUnitSnapshots.Remove(snapshot);
        }
        else
        {
            if (snapshot is null)
            {
                snapshot = new OrgUnitSnapshot { Id = m.OrgUnitId, TenantId = m.TenantId ?? db.CurrentTenantId ?? Guid.Empty };
                db.OrgUnitSnapshots.Add(snapshot);
            }

            snapshot.ParentId = m.ParentId;
            snapshot.Code = m.Code;
            snapshot.NameAr = m.NameAr;
            snapshot.MaterializedPath = m.MaterializedPath;
        }

        await db.SaveChangesAsync(context.CancellationToken);
    }
}

internal static class EmployeeUnitSnapshots
{
    public static async Task SetAsync(ArchiveDbContext db, Guid employeeId, Guid? orgUnitId, Guid? tenantId, CancellationToken ct)
    {
        var snapshot = await db.EmployeeOrgUnitSnapshots.FindAsync([employeeId], ct);
        if (snapshot is null)
        {
            snapshot = new EmployeeOrgUnitSnapshot { EmployeeId = employeeId, TenantId = tenantId ?? db.CurrentTenantId ?? Guid.Empty };
            db.EmployeeOrgUnitSnapshots.Add(snapshot);
        }

        snapshot.PrimaryOrgUnitId = orgUnitId;
        await db.SaveChangesAsync(ct);
    }
}
