using HRManagement.ServiceDefaults.Messaging;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Infrastructure.Repositories;

public class ContractsRepository(ContractsDbContext db) : IContractsRepository
{
    public IQueryable<LeaveRequest> LeaveRequests => db.LeaveRequests;
    public IQueryable<HRManagement.SharedKernel.Entities.EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots => db.EmployeeOrgUnitSnapshots;
    public IQueryable<AdvanceRequest> AdvanceRequests => db.AdvanceRequests;
    public IQueryable<AdministrativeDecision> AdministrativeDecisions => db.AdministrativeDecisions;
    public IQueryable<CommencementRecord> CommencementRecords => db.CommencementRecords;
    public IQueryable<ProbationRecord> ProbationRecords => db.ProbationRecords;
    public IQueryable<SeparationRecord> SeparationRecords => db.SeparationRecords;
    public IQueryable<ContractType> ContractTypes => db.ContractTypes;
    public IQueryable<ContractTypeRegimeMap> ContractTypeRegimeMaps => db.ContractTypeRegimeMaps;
    public IQueryable<Contract> Contracts => db.Contracts;
    public IQueryable<ServiceTransaction> ServiceTransactions => db.ServiceTransactions;
    public IQueryable<LeaveBalance> LeaveBalances => db.LeaveBalances;
    public IQueryable<LeavePolicy> LeavePolicies => db.LeavePolicies;
    public IQueryable<LeaveBalanceEntry> LeaveBalanceEntries => db.LeaveBalanceEntries;
    public IQueryable<LeaveYearRun> LeaveYearRuns => db.LeaveYearRuns;
    public IQueryable<LeaveBalanceAdjustment> LeaveBalanceAdjustments => db.LeaveBalanceAdjustments;
    public IQueryable<LeaveOpeningImport> LeaveOpeningImports => db.LeaveOpeningImports;
    public IQueryable<LeaveRequestRepair> LeaveRequestRepairs => db.LeaveRequestRepairs;

    public bool IsInTransaction => db.Database.CurrentTransaction is not null || !db.Database.IsRelational();

    public void ClearTracked() => db.ChangeTracker.Clear();

    public async Task LockLeaveLimitAsync(Guid employeeId, HR.Contracts.Domain.Enums.LeaveType leaveType, int year, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
            return;
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("PLAN-71: the leave limit's lock is taken inside the approval's transaction.");
        var key = LeaveLimitLockKey(db.CurrentTenantId ?? Guid.Empty, employeeId, leaveType, year);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", ct);
    }

    /// <summary>A stable 64-bit key for the lock of one agency's employee, type and year.</summary>
    public static long LeaveLimitLockKey(Guid tenantId, Guid employeeId, HR.Contracts.Domain.Enums.LeaveType leaveType, int year)
    {
        var text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"lva071-limit|{tenantId:D}|{employeeId:D}|{leaveType}|{year}");
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return BitConverter.ToInt64(hash, 0);
    }
    public IQueryable<AdvanceInstallmentPlan> AdvanceInstallmentPlans => db.AdvanceInstallmentPlans;
    public IQueryable<SeparationChecklist> SeparationChecklists => db.SeparationChecklists;
    public IQueryable<HireChecklist> HireChecklists => db.HireChecklists;

    public IQueryable<HRManagement.SharedKernel.Entities.ProcessIntervention> ProcessInterventions => db.ProcessInterventions;

    public Task<SeparationSagaView?> GetSeparationSagaAsync(Guid separationRecordId, CancellationToken ct) =>
        db.SeparationSagaStates.AsNoTracking()
            .Where(s => s.SeparationRecordId == separationRecordId)
            .OrderByDescending(s => s.UpdatedAt)
            .Select(s => new SeparationSagaView(s.CurrentState, s.IsCompensating, s.CompensatesByMarker))
            .FirstOrDefaultAsync(ct);

    public Task<LeaveRequest?> GetLeaveRequestAsync(Guid id, CancellationToken ct) =>
        db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<AdvanceRequest?> GetAdvanceRequestAsync(Guid id, CancellationToken ct) =>
        db.AdvanceRequests.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<AdministrativeDecision?> GetAdministrativeDecisionAsync(Guid id, CancellationToken ct) =>
        db.AdministrativeDecisions.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<CommencementRecord?> GetCommencementRecordAsync(Guid id, CancellationToken ct) =>
        db.CommencementRecords.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<SeparationRecord?> GetSeparationRecordAsync(Guid id, CancellationToken ct) =>
        db.SeparationRecords.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<ServiceTransaction?> GetServiceTransactionAsync(Guid id, CancellationToken ct) =>
        db.ServiceTransactions
            .Include(x => x.StateHistory)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<Contract?> GetContractAsync(Guid id, CancellationToken ct) =>
        db.Contracts.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task AddAsync<T>(T entity, CancellationToken ct) where T : class =>
        db.Set<T>().AddAsync(entity, ct).AsTask();

    public void Remove<T>(T entity) where T : class => db.Set<T>().Remove(entity);

    public Task<int> SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public Task<T> ExecuteAtomicAsync<T>(Func<CancellationToken, Task<T>> body, CancellationToken ct) =>
        OutboxUnitOfWork.ExecuteAsync(db, body, ct);

    public Task ReloadAsync<T>(T entity, CancellationToken ct) where T : class => db.Entry(entity).ReloadAsync(ct);
}
