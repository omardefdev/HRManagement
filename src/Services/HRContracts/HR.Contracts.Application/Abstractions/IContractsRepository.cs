using HR.Contracts.Domain.Entities;

namespace HR.Contracts.Application.Abstractions;

public interface IContractsRepository
{
    IQueryable<LeaveRequest> LeaveRequests { get; }
    IQueryable<AdvanceRequest> AdvanceRequests { get; }
    IQueryable<AdministrativeDecision> AdministrativeDecisions { get; }
    IQueryable<CommencementRecord> CommencementRecords { get; }
    IQueryable<ProbationRecord> ProbationRecords { get; }
    IQueryable<SeparationRecord> SeparationRecords { get; }
    IQueryable<ContractType> ContractTypes { get; }
    IQueryable<ContractTypeRegimeMap> ContractTypeRegimeMaps { get; }
    IQueryable<Contract> Contracts { get; }
    IQueryable<ServiceTransaction> ServiceTransactions { get; }
    IQueryable<LeaveBalance> LeaveBalances { get; }
    IQueryable<LeavePolicy> LeavePolicies { get; }

    /// <summary>PLAN-71 (§1): the ledger's lines (read here; written by <c>LeaveBalanceLedger</c> alone).</summary>
    IQueryable<LeaveBalanceEntry> LeaveBalanceEntries { get; }

    /// <summary>PLAN-71 (P-5): the record of the leave years' openings and closings. None by default (test doubles).</summary>
    IQueryable<LeaveYearRun> LeaveYearRuns => Enumerable.Empty<LeaveYearRun>().AsQueryable();

    /// <summary>PLAN-71 (P-7): the adjustments of balances. None by default (test doubles).</summary>
    IQueryable<LeaveBalanceAdjustment> LeaveBalanceAdjustments => Enumerable.Empty<LeaveBalanceAdjustment>().AsQueryable();

    /// <summary>PLAN-71 (P-7): the opening files. None by default (test doubles).</summary>
    IQueryable<LeaveOpeningImport> LeaveOpeningImports => Enumerable.Empty<LeaveOpeningImport>().AsQueryable();

    /// <summary>PLAN-71 (P-10): the repairs of broken approved leave requests. None by default (test doubles).</summary>
    IQueryable<LeaveRequestRepair> LeaveRequestRepairs => Enumerable.Empty<LeaveRequestRepair>().AsQueryable();

    /// <summary>
    /// PLAN-71 (P-4): whether a database transaction is open on the context. The ledger changes a balance by a row count that commits at
    /// once outside a transaction, so it refuses to run outside one: the change and its line commit together or not at all.
    /// </summary>
    bool IsInTransaction { get; }

    /// <summary>
    /// PLAN-71 (P-8): a transaction-level lock on one employee's approved days of one type and year — two approvals of the same employee,
    /// type and year cannot both count before either claims. Held until the caller's transaction ends; nothing outside PostgreSQL.
    /// </summary>
    Task LockLeaveLimitAsync(Guid employeeId, HR.Contracts.Domain.Enums.LeaveType leaveType, int year, CancellationToken ct) => Task.CompletedTask;

    /// <summary>PLAN-71 (P-5): forgets every tracked entity (a batch job between its transactions). Nothing by default (test doubles).</summary>
    void ClearTracked()
    {
    }
    IQueryable<AdvanceInstallmentPlan> AdvanceInstallmentPlans { get; }
    IQueryable<SeparationChecklist> SeparationChecklists { get; }
    IQueryable<HireChecklist> HireChecklists { get; }

    /// <summary>PLAN-60: the local copy of each employee's unit (the approval's inbox scope). None by default (test doubles).</summary>
    IQueryable<HRManagement.SharedKernel.Entities.EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots =>
        Enumerable.Empty<HRManagement.SharedKernel.Entities.EmployeeOrgUnitSnapshot>().AsQueryable();

    /// <summary>
    /// PLAN-63 (P-6): what the record's cancel needs of its saga — its state, its mode, and whether this release started it. Null when the
    /// saga has no row (yet, or ever: the seed's records). None by default (test doubles).
    /// </summary>
    Task<SeparationSagaView?> GetSeparationSagaAsync(Guid separationRecordId, CancellationToken ct) =>
        Task.FromResult<SeparationSagaView?>(null);

    /// <summary>PLAN-63 (P-6): the process interventions (tracked), so the record's cancel closes its own. None by default (test doubles).</summary>
    IQueryable<HRManagement.SharedKernel.Entities.ProcessIntervention> ProcessInterventions =>
        Enumerable.Empty<HRManagement.SharedKernel.Entities.ProcessIntervention>().AsQueryable();

    Task<LeaveRequest?> GetLeaveRequestAsync(Guid id, CancellationToken ct);
    Task<AdvanceRequest?> GetAdvanceRequestAsync(Guid id, CancellationToken ct);
    Task<AdministrativeDecision?> GetAdministrativeDecisionAsync(Guid id, CancellationToken ct);
    Task<CommencementRecord?> GetCommencementRecordAsync(Guid id, CancellationToken ct);
    Task<SeparationRecord?> GetSeparationRecordAsync(Guid id, CancellationToken ct);
    Task<ServiceTransaction?> GetServiceTransactionAsync(Guid id, CancellationToken ct);
    Task<Contract?> GetContractAsync(Guid id, CancellationToken ct);
    Task AddAsync<T>(T entity, CancellationToken ct) where T : class;
    void Remove<T>(T entity) where T : class;
    /// <summary>
    /// Re-reads a tracked entity from the database (values and the PostgreSQL xmin concurrency token) and discards its
    /// local changes. Needed after a set-based ExecuteUpdate on the same row (PLAN-38 P6).
    /// </summary>
    Task ReloadAsync<T>(T entity, CancellationToken ct) where T : class;
    Task<int> SaveChangesAsync(CancellationToken ct);

    /// <summary>
    /// PLAN-40 (D-40-2): runs <paramref name="body"/> in one transaction (<c>OutboxUnitOfWork</c>) and saves once more at the
    /// end, for handlers that need <c>ExecuteUpdate</c> or call helpers that save inside.
    /// </summary>
    Task<T> ExecuteAtomicAsync<T>(Func<CancellationToken, Task<T>> body, CancellationToken ct);
}

/// <summary>PLAN-63 (P-6): a separation saga's row as the record's cancel reads it.</summary>
public sealed record SeparationSagaView(string CurrentState, bool IsCompensating, bool CompensatesByMarker);
