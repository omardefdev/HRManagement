using HRManagement.ServiceDefaults.Tenancy;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Infrastructure.Data;

public class ContractsDbContext : TenantAwareDbContext
{
    /// <summary>PLAN-60 (§6): at most one open separation record per employee; its violation reads «يوجد سجل فصل مفتوح لهذا الموظف».</summary>
    public const string SeparationRecordOpenIndexName = "IX_SeparationRecords_Tenant_Employee_Open";

    /// <summary>PLAN-63 (P-6): Compensating is open too (the record still holds the employee until the compensation ends).</summary>
    public const string SeparationRecordOpenIndexFilter =
        "\"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Executing', 'AwaitingIntervention', 'Compensating')";

    public const string ServiceTransactionSeparationIndexName = "IX_ServiceTransactions_SeparationRecordId";

    /// <summary>PLAN-61 (§3-§5): one separation record per inbound source (a disciplinary action, a committee report, a case).</summary>
    public const string SeparationRecordSourceIndexName = "IX_SeparationRecords_Tenant_Source";

    public const string SeparationRecordSourceIndexFilter = "\"SourceEntityId\" IS NOT NULL";

    /// <summary>PLAN-71 (P-5): the shadow column of <see cref="EmployeeOrgUnitSnapshot"/> that holds the hire's service start date.</summary>
    public const string EmployeeServiceStartDateProperty = HR.Contracts.Application.Services.LeaveEntitlementService.ServiceStartDateProperty;

    /// <summary>PLAN-71 (P-7): one applied opening file per agency and year.</summary>
    public const string LeaveOpeningImportAppliedIndexName = HR.Contracts.Application.Services.LeaveOpeningBalanceImport.AppliedIndexName;

    /// <summary>PLAN-71 (P-4): one ledger line per balance, kind, side and source item.</summary>
    public const string LeaveBalanceEntryUniqueIndexName = "IX_LeaveBalanceEntries_Balance_Kind_Side_Source";

    public ContractsDbContext(DbContextOptions<ContractsDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext)
    {
    }

    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<ContractType> ContractTypes => Set<ContractType>();
    public DbSet<ContractTypeRegimeMap> ContractTypeRegimeMaps => Set<ContractTypeRegimeMap>();
    public DbSet<ContractSignature> ContractSignatures => Set<ContractSignature>();
    public DbSet<ProbationRecord> ProbationRecords => Set<ProbationRecord>();
    public DbSet<SeparationRecord> SeparationRecords => Set<SeparationRecord>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<AdvanceRequest> AdvanceRequests => Set<AdvanceRequest>();
    public DbSet<AdministrativeDecision> AdministrativeDecisions => Set<AdministrativeDecision>();
    public DbSet<CommencementRecord> CommencementRecords => Set<CommencementRecord>();
    public DbSet<ServiceTransaction> ServiceTransactions => Set<ServiceTransaction>();
    public DbSet<ServiceTransactionStateHistory> ServiceTransactionStateHistories => Set<ServiceTransactionStateHistory>();
    public DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>();
    /// <summary>PLAN-71 (§1): every movement of a leave balance, written by <c>LeaveBalanceLedger</c> alone.</summary>
    public DbSet<LeaveBalanceEntry> LeaveBalanceEntries => Set<LeaveBalanceEntry>();
    /// <summary>PLAN-71 (P-5): the record of each leave year's opening and closing, by agency.</summary>
    public DbSet<LeaveYearRun> LeaveYearRuns => Set<LeaveYearRun>();
    /// <summary>PLAN-71 (P-7): corrections of a balance, by two people.</summary>
    public DbSet<LeaveBalanceAdjustment> LeaveBalanceAdjustments => Set<LeaveBalanceAdjustment>();
    /// <summary>PLAN-71 (P-7): opening files, their dry runs and applies.</summary>
    public DbSet<LeaveOpeningImport> LeaveOpeningImports => Set<LeaveOpeningImport>();
    /// <summary>PLAN-71 (P-10): repairs of broken approved leave requests, by two people.</summary>
    public DbSet<LeaveRequestRepair> LeaveRequestRepairs => Set<LeaveRequestRepair>();
    public DbSet<LeavePolicy> LeavePolicies => Set<LeavePolicy>();
    public DbSet<AdvanceInstallmentPlan> AdvanceInstallmentPlans => Set<AdvanceInstallmentPlan>();
    public DbSet<SeparationChecklist> SeparationChecklists => Set<SeparationChecklist>();
    /// <summary>PLAN-62 (§3): the items of a leaver's clearance, reported and closed by the services that own them.</summary>
    public DbSet<SeparationClearanceItem> SeparationClearanceItems => Set<SeparationClearanceItem>();
    public DbSet<HireChecklist> HireChecklists => Set<HireChecklist>();
    public DbSet<OrgUnitSnapshot> OrgUnitSnapshots => Set<OrgUnitSnapshot>();
    public DbSet<EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots => Set<EmployeeOrgUnitSnapshot>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<ProcessIntervention> ProcessInterventions => Set<ProcessIntervention>();
    public DbSet<HR.Contracts.Infrastructure.Sagas.SeparationSagaState> SeparationSagaStates =>
        Set<HR.Contracts.Infrastructure.Sagas.SeparationSagaState>();
    public DbSet<HR.Contracts.Infrastructure.Sagas.HireCaseSagaState> HireCaseSagaStates =>
        Set<HR.Contracts.Infrastructure.Sagas.HireCaseSagaState>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ContractType>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();
            entity.Property(e => e.Code).HasMaxLength(50);
            entity.Property(e => e.NameAr).HasMaxLength(200);
            entity.Property(e => e.NameEn).HasMaxLength(200);
        });

        modelBuilder.Entity<Contract>(entity =>
        {
            entity.HasOne(e => e.ContractType)
                  .WithMany()
                  .HasForeignKey(e => e.ContractTypeId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Signatures)
                  .WithOne(s => s.Contract)
                  .HasForeignKey(s => s.ContractId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.Property(e => e.Status)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            // PLAN-63 (P-9): the separation's marker on the contract it ended, with the status before (as the status is stored).
            entity.Property(e => e.StatusBeforeSeparation)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.HasIndex(e => e.TerminatedBySeparationId);

            // FUN-029: offer terms from ICandidateAccepted v4.
            entity.Property(e => e.GradeCode).HasMaxLength(50);
            entity.Property(e => e.AgreedBaseSalary).HasPrecision(18, 2);
            entity.Property(e => e.LegalRegimeId).HasMaxLength(50);
            entity.Property(e => e.EmploymentType).HasMaxLength(20);

            entity.HasIndex(e => new { e.TenantId, e.EmployeeId })
                .IsUnique()
                .HasDatabaseName("IX_Contracts_OneActivePerEmployee")
                .HasFilter("\"Status\" = 'Active'");

            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<ContractSignature>(entity =>
        {
            entity.Property(e => e.SignatureType)
                  .HasConversion<string>()
                  .HasMaxLength(50);
        });

        modelBuilder.Entity<ProbationRecord>(entity =>
        {
            entity.HasOne(e => e.Contract)
                  .WithMany()
                  .HasForeignKey(e => e.ContractId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.Property(e => e.Result)
                  .HasConversion<string>()
                  .HasMaxLength(50);
        });

        modelBuilder.Entity<SeparationRecord>(entity =>
        {
            entity.HasOne(e => e.Contract)
                  .WithMany()
                  .HasForeignKey(e => e.ContractId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.Property(e => e.SeparationType)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.Property(e => e.CancellationReason).HasMaxLength(500);
            entity.Property(e => e.SourceLegalRegimeId).HasMaxLength(50);
            entity.Property(e => e.PayrollRegimeCode).HasMaxLength(50);

            // PLAN-60 (§1, §6): the status as text, the decision's link, the concurrency token, and one open record per employee.
            entity.Property(e => e.Status)
                  .HasConversion<string>()
                  .HasMaxLength(32);
            entity.Property(e => e.WorkflowCode).HasMaxLength(64);
            entity.Property(e => e.RejectionReason).HasMaxLength(1000);
            entity.HasOne(e => e.Decision)
                  .WithMany()
                  .HasForeignKey(e => e.DecisionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId })
                  .IsUnique()
                  .HasFilter(SeparationRecordOpenIndexFilter)
                  .HasDatabaseName(SeparationRecordOpenIndexName);
            entity.HasIndex(e => new { e.Status, e.SubmittedAt });

            // PLAN-61 (§1, §3-§5): the source as text, its evidence, and one record per source.
            entity.Property(e => e.SourceKind)
                  .HasConversion<string>()
                  .HasMaxLength(32);
            entity.Property(e => e.SourceReference).HasMaxLength(200);
            entity.Property(e => e.EvidenceReference).HasMaxLength(200);
            entity.Property(e => e.NoticeExceptionReason).HasMaxLength(1000);
            entity.Property(e => e.LegalRuleStatus).HasMaxLength(32);
            entity.Property(e => e.SourceFinalityConfirmation).HasMaxLength(1000);
            entity.HasIndex(e => new { e.TenantId, e.SourceKind, e.SourceEntityId })
                  .IsUnique()
                  .HasFilter(SeparationRecordSourceIndexFilter)
                  .HasDatabaseName(SeparationRecordSourceIndexName);

            // PLAN-62 (§3): the clearance's status as text (NotStarted for every record before this plan), and the services that reported.
            entity.Property(e => e.ClearanceStatus)
                  .HasConversion<string>()
                  .HasMaxLength(16)
                  .HasDefaultValue(SeparationClearanceStatus.NotStarted)
                  .HasSentinel((SeparationClearanceStatus)(-1));
            entity.Property(e => e.ClearanceReportedServices).HasMaxLength(128);
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-62 (§3): one row per (record, service, item reference): a duplicate report or closure finds its row.
        modelBuilder.Entity<SeparationClearanceItem>(entity =>
        {
            entity.HasOne(e => e.SeparationRecord)
                  .WithMany()
                  .HasForeignKey(e => e.SeparationRecordId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Status)
                  .HasConversion<string>()
                  .HasMaxLength(16);
            entity.Property(e => e.LiabilityAmount).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.SeparationRecordId, e.Service, e.ItemRef }).IsUnique();
        });

        modelBuilder.Entity<LeaveRequest>(entity =>
        {
            entity.Property(e => e.LeaveType)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.Property(e => e.Status)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.HasIndex(e => new { e.TenantId, e.EmployeeId, e.Status })
                .HasDatabaseName("IX_LeaveRequests_Tenant_Employee_Status");

            // PLAN-63 (§3): the separation that cancelled the request, and its status before.
            entity.Property(e => e.StatusBeforeSeparation)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.HasIndex(e => e.CancelledBySeparationId);

            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<AdvanceRequest>(entity =>
        {
            entity.Property(e => e.Amount)
                  .HasPrecision(18, 2);

            entity.Property(e => e.Status)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            // PLAN-63 (§3): the separation that cancelled the pending request.
            entity.HasIndex(e => e.CancelledBySeparationId);

            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<CommencementRecord>(entity =>
        {
            entity.HasOne(e => e.Contract)
                  .WithMany()
                  .HasForeignKey(e => e.ContractId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceTransaction>(entity =>
        {
            entity.Property(e => e.TransactionType)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.Property(e => e.State)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.Property(e => e.ReferenceNumber)
                  .HasMaxLength(100);
            entity.Property(e => e.ArchiveReference).HasMaxLength(ServiceTransaction.ArchiveReferenceMaxLength);

            // FUN-029: explicit recruitment lineage.
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId });
            entity.Property(e => e.PendingContractTerms).HasMaxLength(2000);
            // PLAN-60 (§6): a separation's transaction is found by its record, and each record has one.
            entity.HasIndex(e => e.SeparationRecordId)
                  .IsUnique()
                  .HasFilter("\"SeparationRecordId\" IS NOT NULL")
                  .HasDatabaseName(ServiceTransactionSeparationIndexName);
        });

        modelBuilder.Entity<ContractTypeRegimeMap>(entity =>
        {
            entity.Property(e => e.LegalRegimeId).HasMaxLength(50);
            entity.Property(e => e.EmploymentType).HasMaxLength(20);
            entity.HasOne(e => e.ContractType)
                  .WithMany()
                  .HasForeignKey(e => e.ContractTypeId)
                  .OnDelete(DeleteBehavior.Restrict);
            // FUN-029 (F1): null = "any"; NULLS NOT DISTINCT keeps one (law50, any) row per tenant.
            entity.HasIndex(e => new { e.TenantId, e.LegalRegimeId, e.EmploymentType })
                  .IsUnique()
                  .AreNullsDistinct(false);
        });

        modelBuilder.Entity<ServiceTransactionStateHistory>(entity =>
        {
            // PLAN-40: the id is set by the client. As a generated key, a row added through ServiceTransaction.MoveTo counted as
            // existing, so the save updated nothing (DbUpdateConcurrencyException): every consumer moving a transaction failed.
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.FromState)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.Property(e => e.ToState)
                  .HasConversion<string>()
                  .HasMaxLength(50);

            entity.HasOne(e => e.Transaction)
                  .WithMany(t => t.StateHistory)
                  .HasForeignKey(e => e.TransactionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LeaveBalance>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId, e.LeaveType, e.Year }).IsUnique();
            entity.Property(e => e.LeaveType)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-71 (§1, P-4): the ledger. A line belongs to one balance (never deleted with it), and the same movement — its kind, its
        // side and its source item — is written once (a redelivered message or a second run adds nothing).
        modelBuilder.Entity<LeaveBalanceEntry>(entity =>
        {
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Side).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Source).HasConversion<string>().HasMaxLength(30);
            entity.Property(e => e.SourceRef).HasMaxLength(LeaveBalanceEntry.SourceRefMaxLength);
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.HasOne<LeaveBalance>()
                  .WithMany()
                  .HasForeignKey(e => e.LeaveBalanceId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.LeaveBalanceId, e.Kind, e.Side, e.SourceRef }).IsUnique().HasDatabaseName(LeaveBalanceEntryUniqueIndexName);
            entity.HasIndex(e => new { e.TenantId, e.Source, e.SourceRef });
        });

        modelBuilder.Entity<LeaveBalanceAdjustment>(entity =>
        {
            entity.Property(e => e.LeaveType).HasConversion<string>().HasMaxLength(50);
            entity.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Reason).HasMaxLength(LeaveBalanceAdjustment.ReasonMaxLength);
            entity.Property(e => e.DecisionNote).HasMaxLength(LeaveBalanceAdjustment.ReasonMaxLength);
            entity.HasOne<LeaveBalance>().WithMany().HasForeignKey(e => e.LeaveBalanceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.State, e.CreatedAt });
            entity.HasIndex(e => e.LeaveBalanceId);
        });

        // PLAN-71 (P-10): one pending repair per request and kind.
        modelBuilder.Entity<LeaveRequestRepair>(entity =>
        {
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
            entity.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Reason).HasMaxLength(LeaveRequestRepair.TextMaxLength);
            entity.Property(e => e.Result).HasMaxLength(LeaveRequestRepair.TextMaxLength);
            entity.HasIndex(e => new { e.LeaveRequestId, e.Kind }).IsUnique().HasFilter("\"State\" = 'Pending'");
            entity.HasIndex(e => new { e.TenantId, e.State, e.CreatedAt });
        });

        // PLAN-71 (P-7): an agency's year has at most one applied opening file.
        modelBuilder.Entity<LeaveOpeningImport>(entity =>
        {
            entity.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.FileName).HasMaxLength(200);
            entity.Property(e => e.FileSha256).HasMaxLength(64);
            entity.Property(e => e.Errors).HasMaxLength(LeaveOpeningImport.ErrorsMaxLength);
            entity.HasIndex(e => new { e.TenantId, e.Year })
                  .IsUnique()
                  .HasFilter("\"State\" = 'Applied'")
                  .HasDatabaseName(LeaveOpeningImportAppliedIndexName);
        });

        modelBuilder.Entity<LeaveYearRun>(entity =>
        {
            entity.Property(e => e.Step).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Outcome).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Details).HasMaxLength(LeaveYearRun.DetailsMaxLength);
            entity.HasIndex(e => new { e.TenantId, e.Year, e.Step, e.StartedAt });
        });

        // PLAN-71 (P-5): the date the hire's service starts, as IEmployeeCreated (v7) carried it — HR.Contracts' own column on its copy of
        // the employee (the snapshot class is shared with other services, which do not map it).
        modelBuilder.Entity<EmployeeOrgUnitSnapshot>().Property<DateOnly?>(EmployeeServiceStartDateProperty);

        modelBuilder.Entity<LeavePolicy>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.LeaveType }).IsUnique();
            entity.Property(e => e.LeaveType)
                  .HasConversion<string>()
                  .HasMaxLength(50);
        });

        modelBuilder.Entity<AdvanceInstallmentPlan>(entity =>
        {
            entity.HasOne(e => e.AdvanceRequest)
                  .WithMany()
                  .HasForeignKey(e => e.AdvanceRequestId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.Property(e => e.MonthlyInstallment).HasPrecision(18, 2);
            entity.Property(e => e.RemainingAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<SeparationChecklist>(entity =>
        {
            entity.HasOne(e => e.SeparationRecord)
                  .WithMany()
                  .HasForeignKey(e => e.SeparationRecordId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Step)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
            entity.Property(e => e.SourceSystem).HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.CompletedByName).HasMaxLength(128);
            entity.HasIndex(e => new { e.SeparationRecordId, e.Step }).IsUnique();
            // PLAN-60 (§4): the completion mode as text, the party, and the two-person exception.
            entity.Property(e => e.CompletionMode)
                  .HasConversion<string>()
                  .HasMaxLength(16);
            entity.Property(e => e.PartyName).HasMaxLength(64);
            entity.Property(e => e.ExceptionReason).HasMaxLength(1000);
            entity.Ignore(e => e.IsExcepted);
        });

        modelBuilder.Entity<HireChecklist>(entity =>
        {
            entity.HasOne(e => e.ServiceTransaction)
                  .WithMany()
                  .HasForeignKey(e => e.ServiceTransactionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Step)
                  .HasConversion<string>()
                  .HasMaxLength(50);
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
            entity.Property(e => e.CompletedByName).HasMaxLength(128);
            entity.HasIndex(e => new { e.ServiceTransactionId, e.Step }).IsUnique();
        });

        // PLAN-60 (P-7): the separation sweep lists its tenants from the audit log, outside row security, as the card's and the
        // discipline's do.
        modelBuilder.Entity<EntityAuditLog>().HasIndex(l => new { l.EntityType, l.TenantId });

        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureIdempotencyRecords();
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();
        modelBuilder.ConfigureProcessInterventions();
        modelBuilder.Entity<HR.Contracts.Infrastructure.Sagas.SeparationSagaState>(e =>
        {
            e.ToTable("SeparationSagaStates");
            e.HasKey(x => x.CorrelationId);
            e.Property(x => x.CurrentState).HasMaxLength(64);
            e.Property(x => x.PendingParties).HasMaxLength(500);
            e.Property(x => x.CompletedParties).HasMaxLength(500);
            e.Property(x => x.SourceLegalRegimeId).HasMaxLength(50);
            e.Property(x => x.PayrollRegimeCode).HasMaxLength(50);
            // PLAN-63 (P-5): the saga's mode, whether this release started it (older rows: false), and the decision's number.
            e.Property(x => x.DecisionNumber).HasMaxLength(64);
        });
        modelBuilder.Entity<HR.Contracts.Infrastructure.Sagas.HireCaseSagaState>(e =>
        {
            e.ToTable("HireCaseSagaStates");
            e.HasKey(x => x.CorrelationId);
            e.Property(x => x.CurrentState).HasMaxLength(64);
            e.Property(x => x.PendingParties).HasMaxLength(500);
            e.Property(x => x.CompletedParties).HasMaxLength(500);
        });
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureExportJobs();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UtcDateTimeNormalization.Apply(this);

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = DateTime.UtcNow;
            }
        }

        return await base.SaveChangesAsync(cancellationToken);
    }
}
