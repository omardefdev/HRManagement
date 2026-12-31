using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType;

namespace HR.Core.Infrastructure.Integration;

/// <summary>
/// PLAN-82 (P-6): a new employee with the first employment record of his service and the reason his status history opens with.
/// <paramref name="ImportId"/> and <paramref name="ProvisionIdentity"/> travel on <c>IEmployeeCreated</c>; none means a hire.
/// </summary>
public sealed record NewEmployee(
    Employee Employee, EmploymentRecord Record, string HistoryReason, Guid? ChangedBy = null, Guid? ImportId = null, bool? ProvisionIdentity = null);

public class EmployeeIntegrationService(HRCoreDbContext db, IPublishEndpoint publish)
{
    /// <summary>The employee's form: his first record, open, waiting for its approval, with the regime the form names.</summary>
    public async Task<Employee> CreateEmployeeWithEventAsync(
        Employee employee, string? legalRegimeId = null, CancellationToken cancellationToken = default)
    {
        await CreateEmployeesWithEventsAsync(
        [
            new NewEmployee(employee, new EmploymentRecord
            {
                PositionTitle = "تعيين أولي",
                StartDate = employee.HireDate?.AsUtc() ?? DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc),
                EmploymentType = EmploymentType.Permanent,
                Status = EmploymentStatus.Active.ToString(),
                LegalRegimeId = legalRegimeId,
                Notes = "سجل وظيفي أولي — بانتظار اعتماد السيرة"
            }, "تعيين أولي للموظف")
        ], cancellationToken);
        return employee;
    }

    /// <summary>
    /// PLAN-82 (P-6): the one way an employee is made outside the recruitment, for one or for five hundred: the employee, his status history, his
    /// employment record and one <c>IEmployeeCreated</c>, in one transaction (the caller's, when there is one). The employees are saved first, so a
    /// number that exists fails that save alone, before anything is published.
    /// </summary>
    public async Task CreateEmployeesWithEventsAsync(IReadOnlyList<NewEmployee> newcomers, CancellationToken cancellationToken = default)
    {
        // PLAN-40: the tenant the message carries is stamped by the save (TenantIdStampInterceptor), so the employee is saved
        // before the publish, and one transaction keeps the employee, its first records and IEmployeeCreated together.
        await OutboxUnitOfWork.ExecuteAsync(db, async ct =>
        {
            db.Employees.AddRange(newcomers.Select(n => n.Employee).Where(e => db.Entry(e).State == EntityState.Detached));
            await db.SaveChangesAsync(ct);

            foreach (var newcomer in newcomers)
            {
                var (employee, record) = (newcomer.Employee, newcomer.Record);
                db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
                {
                    EmployeeId = employee.Id,
                    NewStatus = employee.CurrentStatus.ToString(),
                    ChangedAt = DateTime.UtcNow,
                    ChangedBy = newcomer.ChangedBy,
                    Reason = newcomer.HistoryReason
                });
                record.EmployeeId = employee.Id;
                db.EmploymentRecords.Add(record);

                await publish.Publish<IEmployeeCreated>(new
                {
                    EmployeeId = employee.Id,
                    employee.FullName,
                    // Hash, never the raw number: HR Core is the only service entitled to hold it. The save wrote it from the number itself; what the
                    // entity holds after the save is the protected text.
                    NationalIdHash = employee.NationalIdHash ?? PiiMask.Sha256Hex(employee.NationalId),
                    EmploymentType = record.EmploymentType.ToString(),
                    TenantId = employee.TenantId,
                    PrimaryOrgUnitId = employee.PrimaryOrgUnitId,
                    // PLAN-82 (P-6): the regime the form or the file named, as a recruitment's hire sends it.
                    LegalRegimeId = record.LegalRegimeId,
                    PayrollRegimeCode = ServiceRegimeToPayrollMapper.MapToPayrollCode(record.LegalRegimeId),
                    // PLAN-71 (schema 7): the hire date HR.Core holds (none when the form left it empty: HR.Contracts makes no balance then).
                    ServiceStartDate = employee.HireDate is DateTime hire ? DateOnly.FromDateTime(hire) : (DateOnly?)null,
                    newcomer.ImportId,
                    newcomer.ProvisionIdentity,
                    SchemaVersion = 8
                }, ct);
            }
        }, cancellationToken);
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
