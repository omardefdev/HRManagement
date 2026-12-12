using HR.Contracts.Application.Services;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Infrastructure.Consumers;

public class EmployeeCreatedConsumer : IConsumer<IEmployeeCreated>
{
    private readonly ContractsDbContext _db;
    private readonly ILogger<EmployeeCreatedConsumer> _logger;
    private readonly LeaveEntitlementService? _entitlement;
    private readonly IOptions<LeaveYearOpeningOptions>? _opening;
    private readonly TimeProvider _clock;

    public EmployeeCreatedConsumer(ContractsDbContext db, ILogger<EmployeeCreatedConsumer> logger)
        : this(db, logger, null, null, TimeProvider.System)
    {
    }

    [ActivatorUtilitiesConstructor]
    public EmployeeCreatedConsumer(
        ContractsDbContext db,
        ILogger<EmployeeCreatedConsumer> logger,
        LeaveEntitlementService? entitlement,
        IOptions<LeaveYearOpeningOptions>? opening,
        TimeProvider clock)
    {
        _db = db;
        _logger = logger;
        _entitlement = entitlement;
        _opening = opening;
        _clock = clock;
    }

    public async Task Consume(ConsumeContext<IEmployeeCreated> context)
    {
        var m = context.Message;

        await UpsertEmployeeOrgSnapshotAsync(m.EmployeeId, m.TenantId, m.PrimaryOrgUnitId, m.ServiceStartDate, context.CancellationToken);

        // PLAN-71 (P-5): the hire's leave balance for this year (in Damascus) in proportion to its service start, and the next year's
        // inside the opening window. A redelivery makes nothing (the balances exist); HR.Core unreachable throws, so the bus retries.
        await EnsureLeaveBalancesAsync(m, context.CancellationToken);

        // العقود عند التعيين تُنشأ عبر ICandidateAccepted فقط لتجنب الازدواجية.
        var hasAppointmentFlow = await _db.ServiceTransactions.AnyAsync(t =>
            t.EmployeeId == m.EmployeeId && t.TransactionType == HR.Contracts.Domain.Enums.ServiceTransactionType.Appointment);

        if (hasAppointmentFlow)
        {
            _logger.LogInformation(
                "EmployeeCreated: skipping contract provisioning for {EmployeeId} (hire transaction exists)",
                m.EmployeeId);
            await TryMarkPersonalFileStepAsync(m.EmployeeId);
            return;
        }

        var hasContract = await _db.Contracts.AnyAsync(c => c.EmployeeId == m.EmployeeId);
        if (hasContract)
            return;

        _logger.LogInformation(
            "EmployeeCreated: no ICandidateAccepted hire flow for {EmployeeId}; contract not auto-created (use recruitment hire)",
            m.EmployeeId);

        await TryMarkPersonalFileStepAsync(m.EmployeeId);
    }

    private async Task EnsureLeaveBalancesAsync(IEmployeeCreated m, CancellationToken ct)
    {
        if (_entitlement is null)
            return;

        var today = LeaveYearClock.Today(_clock);
        foreach (var year in LeaveYearClock.OpenYears(today, _opening?.Value.DaysAhead ?? new LeaveYearOpeningOptions().DaysAhead))
        {
            var outcome = await _entitlement.EnsureAsync(m.EmployeeId, year, m.ServiceStartDate,
                new LeaveBalanceMovement(LeaveBalanceEntrySource.Hire, $"hire:{m.EmployeeId:D}"), ct);
            if (outcome.Refusal is not null)
                _logger.LogWarning("EmployeeCreated: no leave balance of {Year} for {EmployeeId}: {Reason}", year, m.EmployeeId, outcome.Refusal);
            else if (outcome.Made > 0)
                _logger.LogInformation("EmployeeCreated: {Count} leave balance(s) of {Year} made for {EmployeeId}.", outcome.Made, year, m.EmployeeId);
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task UpsertEmployeeOrgSnapshotAsync(
        Guid employeeId,
        Guid? tenantId,
        Guid? primaryOrgUnitId,
        DateOnly? serviceStartDate,
        CancellationToken ct)
    {
        var snap = await _db.EmployeeOrgUnitSnapshots.FindAsync([employeeId], ct);
        if (snap is null)
        {
            snap = new EmployeeOrgUnitSnapshot
            {
                EmployeeId = employeeId,
                TenantId = tenantId ?? Guid.Empty,
                PrimaryOrgUnitId = primaryOrgUnitId
            };
            _db.EmployeeOrgUnitSnapshots.Add(snap);
        }
        else
        {
            snap.TenantId = tenantId ?? Guid.Empty;
            snap.PrimaryOrgUnitId = primaryOrgUnitId;
        }

        // PLAN-71 (P-5): the service start the event carries (v7); an older event leaves the one already known.
        if (serviceStartDate is DateOnly start)
            _db.Entry(snap).Property<DateOnly?>(ContractsDbContext.EmployeeServiceStartDateProperty).CurrentValue = start;

        await _db.SaveChangesAsync(ct);
    }

    private async Task TryMarkPersonalFileStepAsync(Guid employeeId)
    {
        var txn = await _db.ServiceTransactions
            .Where(t => t.EmployeeId == employeeId
                        && t.TransactionType == ServiceTransactionType.Appointment
                        && t.State != ServiceTransactionState.Archived
                        && t.State != ServiceTransactionState.Cancelled)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();

        if (txn is null)
            return;

        var item = await _db.HireChecklists
            .FirstOrDefaultAsync(c => c.ServiceTransactionId == txn.Id && c.Step == HireStep.PersonalFileOpened);
        if (item is null || item.IsCompleted)
            return;

        HireWorkflowRules.MarkStepCompleted(item, "ملف الموظف في النواة");
        await _db.SaveChangesAsync();
    }
}
