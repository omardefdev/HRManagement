using Auth.Directory.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>PLAN-82 (P-9): the directory's copy of HR.Core's units, so that it can name a login's unit and find «this unit and what is under it».</summary>
public class OrgUnitChangedConsumer(AuthDirectoryDbContext db) : IConsumer<IOrgUnitChanged>
{
    public async Task Consume(ConsumeContext<IOrgUnitChanged> context)
    {
        var m = context.Message;
        var unit = await db.OrgUnitSnapshots.FindAsync([m.OrgUnitId], context.CancellationToken);
        if (m.IsDeleted)
        {
            if (unit is not null)
                db.OrgUnitSnapshots.Remove(unit);
        }
        else
        {
            if (unit is null)
                db.OrgUnitSnapshots.Add(unit = new OrgUnitSnapshot { Id = m.OrgUnitId });
            unit.TenantId = m.TenantId ?? Guid.Empty;
            unit.ParentId = m.ParentId;
            unit.Code = m.Code;
            unit.NameAr = m.NameAr;
            unit.MaterializedPath = m.MaterializedPath;
        }

        await db.SaveChangesAsync(context.CancellationToken);
    }
}
