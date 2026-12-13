using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Enums;
using MassTransit;

namespace HR.Core.Infrastructure.Integration;

public class EmployeeIntegrationService(HRCoreDbContext db, IPublishEndpoint publish)
{
    public async Task<Employee> CreateEmployeeWithEventAsync(Employee employee, CancellationToken cancellationToken = default)
    {
        // PLAN-40: the tenant the message carries is stamped by the save (TenantIdStampInterceptor), so the employee is saved
        // before the publish, and one transaction keeps the employee, its first records and IEmployeeCreated together.
        await OutboxUnitOfWork.ExecuteAsync(db, async ct =>
        {
            await db.SaveChangesAsync(ct);

            db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
            {
                EmployeeId = employee.Id,
                NewStatus = employee.CurrentStatus.ToString(),
                ChangedAt = DateTime.UtcNow,
                Reason = "تعيين أولي للموظف"
            });

            if (!await db.EmploymentRecords.AnyAsync(e => e.EmployeeId == employee.Id, ct))
            {
                db.EmploymentRecords.Add(new EmploymentRecord
                {
                    EmployeeId = employee.Id,
                    PositionTitle = "تعيين أولي",
                    StartDate = employee.HireDate?.AsUtc()
                        ?? DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc),
                    EmploymentType = EmploymentType.Permanent,
                    Status = EmploymentStatus.Active.ToString(),
                    Notes = "سجل وظيفي أولي — بانتظار اعتماد السيرة"
                });
            }

            await publish.Publish<IEmployeeCreated>(new
            {
                EmployeeId = employee.Id,
                employee.FullName,
                // Hash, never the raw number: HR Core is the only service entitled to hold it.
                NationalIdHash = PiiMask.Sha256Hex(employee.NationalId),
                EmploymentType = EmploymentType.Permanent.ToString(),
                TenantId = employee.TenantId,
                PrimaryOrgUnitId = employee.PrimaryOrgUnitId,
                // PLAN-71 (schema 7): the hire date HR.Core holds (none when the form left it empty: HR.Contracts makes no balance then).
                ServiceStartDate = employee.HireDate is DateTime hire ? DateOnly.FromDateTime(hire) : (DateOnly?)null,
                SchemaVersion = 7
            }, ct);
        }, cancellationToken);
        return employee;
    }

    /// <summary>Stages <c>IEmployeeStatusChanged</c>; the caller's single save writes it with the status change (PLAN-40).</summary>
    [StagesOutboxMessages]
    public async Task PublishStatusChangedIfNeededAsync(
        Employee employee,
        EmploymentStatus oldStatus,
        EmploymentStatus newStatus,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (oldStatus == newStatus)
            return;

        await publish.Publish<IEmployeeStatusChanged>(new
        {
            EmployeeId = employee.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Reason = reason,
            ChangedAt = DateTime.UtcNow
        }, cancellationToken);
    }
}
