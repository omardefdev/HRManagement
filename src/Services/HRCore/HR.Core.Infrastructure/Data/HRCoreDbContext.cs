using HR.Core.Domain.Entities.CodeGeneration;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Entities.Seeding;
using HR.Core.Domain.Entities.Workflow;
using HR.Core.Domain.Entities.Policy;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Benefits;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Signatures;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Signatures;
using HR.Core.Infrastructure.Services.Attendance;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Data;

public class HRCoreDbContext : TenantAwareDbContext
{
    public HRCoreDbContext(DbContextOptions<HRCoreDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext) { }

    /// <summary>
    /// PLAN-48 (§1): every HR.Core context, in every host and test, refuses a national row (an <see cref="INationalShared"/>
    /// entity of the national tenant) written outside the national tenant or an explicit seed scope. HR.Core's host registers the
    /// guard before the tenant stamp (so an agency's insert of a national row is refused by the guard, with its 403); a context
    /// built without it (tests, tools) gets it here, after the interceptors it has.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        var registered = optionsBuilder.Options.FindExtension<Microsoft.EntityFrameworkCore.Infrastructure.CoreOptionsExtension>()?
            .Interceptors?.OfType<NationalSharedWriteGuard>().Any() == true;
        if (!registered)
            optionsBuilder.AddInterceptors(new NationalSharedWriteGuard(TenantContext));
    }

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeCorrection> EmployeeCorrections => Set<EmployeeCorrection>();
    public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();
    public DbSet<EmploymentRecord> EmploymentRecords => Set<EmploymentRecord>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<Qualification> Qualifications => Set<Qualification>();
    public DbSet<ContactInfo> ContactInfos => Set<ContactInfo>();
    public DbSet<EmploymentStatusHistory> EmploymentStatusHistories => Set<EmploymentStatusHistory>();
    /// <summary>PLAN-76 (P-8): the sanctions in force, one row per disciplinary decision.</summary>
    public DbSet<ActiveSanction> ActiveSanctions => Set<ActiveSanction>();
    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();
    public DbSet<HRManagement.SharedKernel.Tenancy.Tenant> Tenants => Set<HRManagement.SharedKernel.Tenancy.Tenant>();
    public DbSet<TenantAssignmentRule> TenantAssignmentRules => Set<TenantAssignmentRule>();
    public DbSet<TenantQuarantineEntry> TenantQuarantineEntries => Set<TenantQuarantineEntry>();
    public DbSet<HRManagement.SharedKernel.SeparationOfDuties.SodRule> SodRules => Set<HRManagement.SharedKernel.SeparationOfDuties.SodRule>();
    public DbSet<HRManagement.SharedKernel.SeparationOfDuties.ConflictingRolePair> ConflictingRolePairs => Set<HRManagement.SharedKernel.SeparationOfDuties.ConflictingRolePair>();
    public DbSet<HRManagement.SharedKernel.SeparationOfDuties.ApprovalDelegation> ApprovalDelegations => Set<HRManagement.SharedKernel.SeparationOfDuties.ApprovalDelegation>();
    public DbSet<PerformanceEvaluation> PerformanceEvaluations => Set<PerformanceEvaluation>();
    public DbSet<ApprovedCV> ApprovedCVs => Set<ApprovedCV>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<WorkforcePlan> WorkforcePlans => Set<WorkforcePlan>();
    public DbSet<WorkforcePlanLine> WorkforcePlanLines => Set<WorkforcePlanLine>();
    public DbSet<FinanceBudgetImportBatch> FinanceBudgetImportBatches => Set<FinanceBudgetImportBatch>();
    public DbSet<FinanceBudgetLine> FinanceBudgetLines => Set<FinanceBudgetLine>();
    public DbSet<JobCatalogImportBatch> JobCatalogImportBatches => Set<JobCatalogImportBatch>();
    public DbSet<JobCatalogImportLine> JobCatalogImportLines => Set<JobCatalogImportLine>();
    public DbSet<HrStatisticReport> HrStatisticReports => Set<HrStatisticReport>();
    public DbSet<DailyAttendanceRecord> DailyAttendanceRecords => Set<DailyAttendanceRecord>();
    public DbSet<AttendancePeriod> AttendancePeriods => Set<AttendancePeriod>();
    public DbSet<AttendancePeriodClosure> AttendancePeriodClosures => Set<AttendancePeriodClosure>();
    public DbSet<AttendanceEmployeeSummary> AttendanceEmployeeSummaries => Set<AttendanceEmployeeSummary>();
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();
    public DbSet<FieldInspectionVisit> FieldInspectionVisits => Set<FieldInspectionVisit>();
    public DbSet<DiwanCorrespondence> DiwanCorrespondences => Set<DiwanCorrespondence>();
    public DbSet<RecruitmentApplication> RecruitmentApplications => Set<RecruitmentApplication>();
    public DbSet<RecruitmentApplicationEvent> RecruitmentApplicationEvents => Set<RecruitmentApplicationEvent>();
    public DbSet<CandidateDocument> CandidateDocuments => Set<CandidateDocument>();
    public DbSet<CandidateNotification> CandidateNotifications => Set<CandidateNotification>();
    public DbSet<CandidateRetentionRun> CandidateRetentionRuns => Set<CandidateRetentionRun>();
    public DbSet<CandidateOtpChallenge> CandidateOtpChallenges => Set<CandidateOtpChallenge>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalStep> ApprovalSteps => Set<ApprovalStep>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<ShiftRoster> ShiftRosters => Set<ShiftRoster>();
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();
    public DbSet<CareerPath> CareerPaths => Set<CareerPath>();
    public DbSet<CareerPathStep> CareerPathSteps => Set<CareerPathStep>();
    public DbSet<KeyPosition> KeyPositions => Set<KeyPosition>();
    public DbSet<SuccessionPlan> SuccessionPlans => Set<SuccessionPlan>();
    public DbSet<SuccessorCandidate> SuccessorCandidates => Set<SuccessorCandidate>();
    public DbSet<InternalVacancy> InternalVacancies => Set<InternalVacancy>();
    public DbSet<InternalApplication> InternalApplications => Set<InternalApplication>();
    public DbSet<PublicJobPosting> PublicJobPostings => Set<PublicJobPosting>();
    public DbSet<CitizenApplication> CitizenApplications => Set<CitizenApplication>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();
    public DbSet<FileReferenceOutboxMessage> FileReferenceOutbox => Set<FileReferenceOutboxMessage>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();

    // PLAN-82 (P-5): the units and employees an agency is brought in with.
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRow> ImportRows => Set<ImportRow>();
    public DbSet<AgencyImportSignature> AgencyImportSignatures => Set<AgencyImportSignature>();
    public DbSet<MasterDataDuplicateCase> MasterDataDuplicateCases => Set<MasterDataDuplicateCase>();
    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    public DbSet<WorkflowInstance> WorkflowInstances => Set<WorkflowInstance>();
    public DbSet<SignatureRecord> SignatureRecords => Set<SignatureRecord>();
    public DbSet<ReferenceCatalogEntry> ReferenceCatalogEntries => Set<ReferenceCatalogEntry>();
    public DbSet<LegislationSource> LegislationSources => Set<LegislationSource>();
    public DbSet<LegislationKeyArticle> LegislationKeyArticles => Set<LegislationKeyArticle>();
    public DbSet<LegislationInstrumentLink> LegislationInstrumentLinks => Set<LegislationInstrumentLink>();
    public DbSet<LegislationSourceAlias> LegislationSourceAliases => Set<LegislationSourceAlias>();
    public DbSet<LegalRegime> LegalRegimes => Set<LegalRegime>();
    public DbSet<BenefitPlan> BenefitPlans => Set<BenefitPlan>();
    public DbSet<ServiceRegimeException> ServiceRegimeExceptions => Set<ServiceRegimeException>();
    public DbSet<EmploymentRegimeTransition> EmploymentRegimeTransitions => Set<EmploymentRegimeTransition>();

    /// <summary>PLAN-82 (P-10): the regimes one person proposed, decided by another.</summary>
    public DbSet<EmployeeRegimeClassificationRequest> EmployeeRegimeClassificationRequests => Set<EmployeeRegimeClassificationRequest>();
    public DbSet<OrgUnitVersion> OrgUnitVersions => Set<OrgUnitVersion>();
    public DbSet<JobCatalogEntry> JobCatalogEntries => Set<JobCatalogEntry>();
    public DbSet<FundedPosition> FundedPositions => Set<FundedPosition>();

    /// <summary>PLAN-74 (P-6): the positions held for approved promotions.</summary>
    public DbSet<PromotionPositionHold> PromotionPositionHolds => Set<PromotionPositionHold>();

    /// <summary>PLAN-74 (P-9): the employees' delegations, as HR.Movements executed and ended them.</summary>
    public DbSet<DelegationRecord> DelegationRecords => Set<DelegationRecord>();
    public DbSet<EstablishmentChangeRequest> EstablishmentChangeRequests => Set<EstablishmentChangeRequest>();
    public DbSet<EstablishmentChangeLog> EstablishmentChangeLogs => Set<EstablishmentChangeLog>();
    public DbSet<JobCatalogVersion> JobCatalogVersions => Set<JobCatalogVersion>();
    public DbSet<FundedPositionVersion> FundedPositionVersions => Set<FundedPositionVersion>();

    /// <summary>PLAN-63 (§1): what HR.Core's separation party did, one row per separation.</summary>
    public DbSet<SeparationEffect> SeparationEffects => Set<SeparationEffect>();
    public DbSet<RecruitmentRequisition> RecruitmentRequisitions => Set<RecruitmentRequisition>();
    public DbSet<RecruitmentCompetition> RecruitmentCompetitions => Set<RecruitmentCompetition>();
    public DbSet<CompetitionLine> CompetitionLines => Set<CompetitionLine>();
    public DbSet<CompetitionPreference> CompetitionPreferences => Set<CompetitionPreference>();
    public DbSet<ExamSession> ExamSessions => Set<ExamSession>();
    public DbSet<ExamCandidate> ExamCandidates => Set<ExamCandidate>();
    public DbSet<ExamMarkerAssignment> ExamMarkerAssignments => Set<ExamMarkerAssignment>();
    public DbSet<ExamScore> ExamScores => Set<ExamScore>();
    public DbSet<CompetitionResultVersion> CompetitionResultVersions => Set<CompetitionResultVersion>();
    public DbSet<CompetitionResult> CompetitionResults => Set<CompetitionResult>();
    public DbSet<CompetitionAllocation> CompetitionAllocations => Set<CompetitionAllocation>();
    public DbSet<CompetitionReserveEntry> CompetitionReserveEntries => Set<CompetitionReserveEntry>();
    public DbSet<OfferLetter> OfferLetters => Set<OfferLetter>();
    public DbSet<SelectionCommitteeSession> SelectionCommitteeSessions => Set<SelectionCommitteeSession>();
    public DbSet<SelectionCommitteeMember> SelectionCommitteeMembers => Set<SelectionCommitteeMember>();
    public DbSet<SelectionCommitteeMemberCoi> SelectionCommitteeMemberCois => Set<SelectionCommitteeMemberCoi>();
    public DbSet<SelectionCommitteeVote> SelectionCommitteeVotes => Set<SelectionCommitteeVote>();
    public DbSet<SelectionCommitteeDecision> SelectionCommitteeDecisions => Set<SelectionCommitteeDecision>();
    public DbSet<RecruitmentAppeal> RecruitmentAppeals => Set<RecruitmentAppeal>();
    public DbSet<RecruitmentInterviewSlot> RecruitmentInterviewSlots => Set<RecruitmentInterviewSlot>();
    public DbSet<RecruitmentInterviewPanelMember> RecruitmentInterviewPanelMembers => Set<RecruitmentInterviewPanelMember>();
    public DbSet<RecruitmentAssessmentCriteria> RecruitmentAssessmentCriteria => Set<RecruitmentAssessmentCriteria>();
    public DbSet<RecruitmentAssessmentScore> RecruitmentAssessmentScores => Set<RecruitmentAssessmentScore>();
    public DbSet<PolicyTemplate> PolicyTemplates => Set<PolicyTemplate>();
    public DbSet<PolicyTemplateVersion> PolicyTemplateVersions => Set<PolicyTemplateVersion>();
    public DbSet<PolicyRule> PolicyRules => Set<PolicyRule>();
    public DbSet<PolicyFactsSchemaEntity> PolicyFactsSchemas => Set<PolicyFactsSchemaEntity>();
    public DbSet<PolicyPublication> PolicyPublications => Set<PolicyPublication>();
    public DbSet<PolicySimulationRun> PolicySimulationRuns => Set<PolicySimulationRun>();
    public DbSet<PolicyEnforcementLedger> PolicyEnforcementLedgers => Set<PolicyEnforcementLedger>();
    public DbSet<PolicyWorkflowBinding> PolicyWorkflowBindings => Set<PolicyWorkflowBinding>();
    public DbSet<PolicyVersionEdit> PolicyVersionEdits => Set<PolicyVersionEdit>();
    public DbSet<PolicySeedApplication> PolicySeedApplications => Set<PolicySeedApplication>();

    /// <summary>PLAN-47 (D-POL-12): the filtered unique index that allows one draft per policy template.</summary>
    public const string OneDraftPerTemplateIndex = "IX_PolicyTemplateVersions_OneDraftPerTemplate";
    public DbSet<CodePolicyTemplate> CodePolicyTemplates => Set<CodePolicyTemplate>();
    public DbSet<CodePolicyVersion> CodePolicyVersions => Set<CodePolicyVersion>();
    public DbSet<CodePolicyRule> CodePolicyRules => Set<CodePolicyRule>();
    public DbSet<CodeSequenceCounter> CodeSequenceCounters => Set<CodeSequenceCounter>();
    public DbSet<CodeIssuance> CodeIssuances => Set<CodeIssuance>();
    public DbSet<SeedPackApplication> SeedPackApplications => Set<SeedPackApplication>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // PLAN-76 (P-8): one row per decision and agency (the claim of the effect's message); a tenant table (ER076_ActiveSanction).
        modelBuilder.Entity<ActiveSanction>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.ActionId }).IsUnique().HasDatabaseName("IX_ActiveSanctions_OnePerDecision");
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            entity.HasIndex(e => new { e.TenantId, e.SuspensionEndedOn, e.SuspensionLastDay });
            entity.Property(e => e.SanctionCode).HasMaxLength(32);
            entity.Property(e => e.SanctionName).HasMaxLength(200);
            entity.Property(e => e.Category).HasMaxLength(16);
            entity.Property(e => e.LegalReference).HasMaxLength(140);
            entity.Property(e => e.RevisionOutcome).HasMaxLength(16);
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<MasterDataDuplicateCase>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.Status, e.OpenedAt });
            entity.Property(e => e.CaseType).HasMaxLength(64);
            entity.Property(e => e.NormalizedKey).HasMaxLength(64);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Notes).HasMaxLength(2000);
        });

        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.NationalIdHash }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.FullNameNormalized });
            entity.ConfigureOptimisticConcurrency(this);
            entity.HasOne(e => e.PrimaryOrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.PrimaryOrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Employee>()
                  .WithMany()
                  .HasForeignKey(e => e.MergedIntoEmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.LegalHoldReason).HasMaxLength(500);
            entity.Property(e => e.FirstNameNormalized).HasMaxLength(100);
            entity.Property(e => e.MiddleNameNormalized).HasMaxLength(100);
            entity.Property(e => e.LastNameNormalized).HasMaxLength(100);
            entity.Property(e => e.FullNameNormalized).HasMaxLength(300);
        });

        modelBuilder.Entity<EmployeeCorrection>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Corrections)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.Reason).HasMaxLength(1000);
            entity.HasIndex(e => new { e.EmployeeId, e.Status });
        });

        modelBuilder.Entity<EmployeeProfile>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Profiles)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmploymentRecord>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.EmploymentRecords)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.LegalRegime)
                  .WithMany()
                  .HasForeignKey(e => e.LegalRegimeId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EmployeeDocument>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Documents)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Qualification>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Qualifications)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ContactInfo>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Contacts)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmploymentStatusHistory>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.StatusHistory)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.EmploymentRecord)
                  .WithMany()
                  .HasForeignKey(e => e.EmploymentRecordId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrgUnit>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
            entity.HasIndex(e => e.MaterializedPath);
            entity.HasIndex(e => new { e.TenantId, e.MaterializedPath });
            entity.HasOne(e => e.Parent)
                  .WithMany(e => e.Children)
                  .HasForeignKey(e => e.ParentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.HeadEmployee)
                  .WithMany()
                  .HasForeignKey(e => e.HeadEmployeeId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<HRManagement.SharedKernel.Tenancy.Tenant>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<TenantAssignmentRule>(entity =>
        {
            entity.HasIndex(e => new { e.TargetTable, e.DiscoveryMethod, e.TargetTenantId });
        });

        modelBuilder.Entity<TenantQuarantineEntry>(entity =>
        {
            entity.HasIndex(e => new { e.ServiceName, e.TableName, e.RecordId }).IsUnique();
        });

        modelBuilder.Entity<HRManagement.SharedKernel.SeparationOfDuties.SodRule>(entity =>
        {
            entity.HasIndex(e => e.EntityType).IsUnique();
            entity.HasData(HRManagement.SharedKernel.SeparationOfDuties.SodMatrixDefaults.CreateDefaultRules());
        });

        modelBuilder.Entity<HRManagement.SharedKernel.SeparationOfDuties.ConflictingRolePair>(entity =>
        {
            entity.HasIndex(e => new { e.RoleA, e.RoleB }).IsUnique();
            entity.HasData(HRManagement.SharedKernel.SeparationOfDuties.SodMatrixDefaults.CreateDefaultConflicts());
        });

        modelBuilder.Entity<HRManagement.SharedKernel.SeparationOfDuties.ApprovalDelegation>(entity =>
        {
            entity.HasIndex(e => new { e.PrincipalId, e.DelegateId, e.ActiveFrom });
            entity.HasIndex(e => new { e.IsRevoked, e.ActiveUntil });
            // PLAN-50 (D-50-2): the lookup finds a delegate by employee.
            entity.HasIndex(e => new { e.DelegateEmployeeId, e.IsRevoked, e.ActiveUntil });
            entity.ToTable(t =>
            {
                // PLAN-50 (D-WF-5, D-50-4): a delegation in force always names its role; HCM050 revoked the older rows that did not.
                t.HasCheckConstraint(
                    "CK_ApprovalDelegations_ActiveHasRole",
                    "\"IsRevoked\" OR (\"RoleScope\" IS NOT NULL AND trim(\"RoleScope\") <> '')");
                // PLAN-50 (D-50-2): every delegation names its delegate, by employee or (older rows) by user.
                t.HasCheckConstraint(
                    "CK_ApprovalDelegations_HasDelegate",
                    "\"DelegateEmployeeId\" IS NOT NULL OR \"DelegateId\" IS NOT NULL");
            });
        });

        modelBuilder.Entity<PerformanceEvaluation>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany(emp => emp.Evaluations)
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApprovedCV>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.ConfigureIntegrationMessageReceipts();
        modelBuilder.ConfigureMassTransitOutbox();

        modelBuilder.Entity<WorkforcePlan>(entity =>
        {
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<WorkforcePlanLine>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.WorkforcePlanId });
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne(e => e.WorkforcePlan)
                  .WithMany(p => p.Lines)
                  .HasForeignKey(e => e.WorkforcePlanId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.JobCatalogEntry)
                  .WithMany()
                  .HasForeignKey(e => e.JobCatalogEntryId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<FinanceBudgetImportBatch>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.FiscalYear, e.ImportedAt });
            entity.Property(e => e.SourceFileName).HasMaxLength(260);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ErrorSummary).HasMaxLength(2000);
        });

        modelBuilder.Entity<FinanceBudgetLine>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.BatchId, e.CostCenter });
            entity.Property(e => e.CostCenter).HasMaxLength(50);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.ExternalReference).HasMaxLength(100);
            entity.HasOne(e => e.Batch)
                  .WithMany(b => b.Lines)
                  .HasForeignKey(e => e.BatchId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<JobCatalogImportBatch>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.ImportedAt });
            entity.Property(e => e.SourceFileName).HasMaxLength(260);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ImportMode).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ErrorSummary).HasMaxLength(2000);
            entity.HasOne(e => e.EstablishmentChangeRequest)
                  .WithMany()
                  .HasForeignKey(e => e.EstablishmentChangeRequestId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<JobCatalogImportLine>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.BatchId, e.LineNumber });
            entity.Property(e => e.TitleAr).HasMaxLength(200);
            entity.Property(e => e.TitleEn).HasMaxLength(200);
            entity.Property(e => e.DescriptionAr).HasMaxLength(2000);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.JobClassificationCode).HasMaxLength(100);
            entity.Property(e => e.LegacyJobCode).HasMaxLength(20);
            entity.Property(e => e.ValidationError).HasMaxLength(500);
            entity.HasOne(e => e.Batch)
                  .WithMany(b => b.Lines)
                  .HasForeignKey(e => e.BatchId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HrStatisticReport>(entity =>
        {
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DailyAttendanceRecord>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.EmployeeId, e.AttendanceDate }).IsUnique();
            // PLAN-57 (§2): what wrote the day; every record that existed before is a manual one (the migration marks the leave-made).
            entity.Property(e => e.Source).HasDefaultValue(AttendanceRecordSource.Manual);
            entity.Property(e => e.SourceReference).HasMaxLength(100);
        });

        // PLAN-57 (§1): the attendance period, its closing acts, and one versioned summary per employee and period.
        modelBuilder.Entity<AttendancePeriod>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.PeriodStart }).IsUnique();
        });

        modelBuilder.Entity<AttendancePeriodClosure>(entity =>
        {
            entity.HasOne(e => e.Period)
                  .WithMany()
                  .HasForeignKey(e => e.AttendancePeriodId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AttendanceEmployeeSummary>(entity =>
        {
            entity.HasOne(e => e.Period)
                  .WithMany()
                  .HasForeignKey(e => e.AttendancePeriodId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            // One summary per employee and period: two concurrent closes meet here, and the loser writes nothing (rule 6).
            entity.HasIndex(e => new { e.AttendancePeriodId, e.EmployeeId }).IsUnique();
            entity.HasIndex(e => e.EmployeeId);
            // A correction raises the version under xmin: two approvals for one summary cannot both write the same version.
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-57 (§3): a change of a locked day; one request waits per employee and day.
        modelBuilder.Entity<AttendanceCorrection>(entity =>
        {
            entity.HasOne(e => e.Period)
                  .WithMany()
                  .HasForeignKey(e => e.AttendancePeriodId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.EmployeeId, e.AttendanceDate })
                  .IsUnique()
                  .HasFilter("\"Status\" = 0")
                  .HasDatabaseName("IX_AttendanceCorrections_OnePendingPerDay");
            // A leave event makes one system correction per day, however often it is delivered.
            entity.HasIndex(e => new { e.EmployeeId, e.AttendanceDate, e.SourceReference })
                  .IsUnique()
                  .HasFilter("\"SourceReference\" IS NOT NULL")
                  .HasDatabaseName("IX_AttendanceCorrections_OnePerLeaveEventDay");
            entity.HasIndex(e => new { e.TenantId, e.Status });
            // An approval and a rejection of one request at once: the second to save is refused, not written over the first.
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<DiwanCorrespondence>(entity =>
        {
            entity.HasOne(e => e.RelatedEmployee)
                  .WithMany()
                  .HasForeignKey(e => e.RelatedEmployeeId)
                  .OnDelete(DeleteBehavior.SetNull);
            // PLAN-52 (D-52-2): the scope key.
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<FieldInspectionVisit>(entity =>
        {
            // PLAN-52 (D-52-2): the scope key.
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RecruitmentApplication>(entity =>
        {
            entity.HasOne(e => e.HiredEmployee)
                  .WithMany()
                  .HasForeignKey(e => e.HiredEmployeeId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Requisition)
                  .WithMany()
                  .HasForeignKey(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.CriteriaVersion)
                  .WithMany()
                  .HasForeignKey(e => e.CriteriaVersionId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.ActiveOfferLetter)
                  .WithMany()
                  .HasForeignKey(e => e.ActiveOfferLetterId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId });
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId, e.Rank })
                  .IsUnique()
                  .HasFilter("\"Rank\" IS NOT NULL AND \"RequisitionId\" IS NOT NULL");
            entity.Property(e => e.NationalIdHash).HasMaxLength(64);
            entity.Property(e => e.AppealStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.RejectionKind).HasConversion<string>().HasMaxLength(32);
            entity.HasOne(e => e.SourceInternalApplication)
                  .WithMany()
                  .HasForeignKey(e => e.SourceInternalApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.IntakeChannel).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.YearsOfExperience).HasPrecision(4, 1);
            // HCM-031 (PLAN-31): one application per person per competition; RequisitionId stays null until allocation.
            entity.HasOne(e => e.Competition)
                  .WithMany()
                  .HasForeignKey(e => e.CompetitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.CompetitionLine)
                  .WithMany()
                  .HasForeignKey(e => e.CompetitionLineId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.CompetitionId, e.NationalIdHash })
                  .IsUnique()
                  .HasFilter("\"CompetitionId\" IS NOT NULL AND \"NationalIdHash\" IS NOT NULL");
            entity.HasIndex(e => new { e.TenantId, e.CompetitionId, e.Status });
            // HCM-032 (PLAN-32, P5): the report cohort (applications applied in a period); EXPLAIN showed a sequential scan.
            entity.HasIndex(e => new { e.TenantId, e.AppliedAt });
        });

        // HCM-030 (B1): append-only application event log (no PII).
        modelBuilder.Entity<RecruitmentApplicationEvent>(entity =>
        {
            entity.HasOne<RecruitmentApplication>()
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.EventType).HasMaxLength(40);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.OccurredAt });
            // HCM-032 (PLAN-32, P5): hired-time lookups (StatusChanged → Hired) and period event queries; EXPLAIN showed a
            // sequential scan of the events in the hires sub-plan.
            entity.HasIndex(e => new { e.TenantId, e.EventType, e.ToStatus, e.OccurredAt });
            entity.HasIndex(e => e.OccurredAt)
                  .HasFilter("\"NotificationsPlannedAt\" IS NULL")
                  .HasDatabaseName("IX_RecruitmentApplicationEvents_NotificationsPending");
        });

        // HCM-030 (E3): candidate documents (bytes in File.Storage, referenced as hr-core:CandidateDocument:{Id:N}:FileId).
        modelBuilder.Entity<CandidateDocument>(entity =>
        {
            entity.HasOne<RecruitmentApplication>()
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CitizenApplication>()
                  .WithMany()
                  .HasForeignKey(e => e.CitizenApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.DocumentType).HasMaxLength(20);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.UploadedAt });
            entity.HasIndex(e => new { e.TenantId, e.FileId }).IsUnique();
        });

        // COM-030 (PLAN-30 F3): candidate notifications (durable queue + history; masked recipient only).
        modelBuilder.Entity<CandidateNotification>(entity =>
        {
            entity.HasOne<RecruitmentApplication>()
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<RecruitmentApplicationEvent>()
                  .WithMany()
                  .HasForeignKey(e => e.EventId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.EventType).HasMaxLength(40);
            entity.Property(e => e.Channel).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.CreatedAt });
            entity.HasIndex(e => e.NextAttemptAt)
                  .HasFilter("\"Status\" = 'Pending'")
                  .HasDatabaseName("IX_CandidateNotifications_PendingDue");
        });

        // HCM-030 (G3): candidate retention run log (one row per tenant per run; counts only).
        modelBuilder.Entity<CandidateRetentionRun>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.StartedAt });
        });

        // HCM-030 (PLAN-30 H1): /careers/my one-time codes (HMAC only; removed with the citizen row).
        modelBuilder.Entity<CandidateOtpChallenge>(entity =>
        {
            entity.HasOne<CitizenApplication>()
                  .WithMany()
                  .HasForeignKey(e => e.CitizenApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Channel).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(e => new { e.TenantId, e.CitizenApplicationId, e.CreatedAt });
        });

        modelBuilder.Entity<RecruitmentAssessmentCriteria>(entity =>
        {
            entity.HasOne(e => e.Requisition)
                  .WithMany()
                  .HasForeignKey(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId, e.VersionNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"IsActive\" = true")
                  .HasDatabaseName("IX_RecruitmentAssessmentCriteria_Tenant_Requisition_Active");
        });

        modelBuilder.Entity<RecruitmentAssessmentScore>(entity =>
        {
            entity.HasOne(e => e.RecruitmentApplication)
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.CriteriaVersion)
                  .WithMany()
                  .HasForeignKey(e => e.CriteriaVersionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.Score).HasPrecision(7, 2);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.AssessorUserId, e.ItemKey }).IsUnique();
        });

        modelBuilder.Entity<OfferLetter>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.OfferNumber }).IsUnique();
            entity.HasOne(e => e.RecruitmentApplication)
                  .WithMany(a => a.OfferLetters)
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.FundedPosition)
                  .WithMany()
                  .HasForeignKey(e => e.FundedPositionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.LegalSource)
                  .WithMany()
                  .HasForeignKey(e => e.LegalSourceId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.Status })
                  .HasFilter("\"Status\" IN (2, 3)")
                  .IsUnique();
            entity.Property(e => e.GradeMinSalary).HasPrecision(18, 2);
            entity.Property(e => e.GradeMaxSalary).HasPrecision(18, 2);
            // HCM-032 (PLAN-32): nullable; old declines stay null («غير مصنف»).
            entity.Property(e => e.DeclineReasonCategory).HasConversion<string>().HasMaxLength(20);
            // HCM-029 (D2): hex SHA-256 → char(64).
            entity.Property(e => e.DocumentSha256).HasMaxLength(64).IsFixedLength();
        });

        modelBuilder.Entity<ApprovalRequest>(entity =>
        {
            entity.HasIndex(e => new { e.EntityType, e.EntityId });
            entity.HasIndex(e => e.Status);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<ApprovalStep>(entity =>
        {
            entity.HasOne(e => e.ApprovalRequest)
                  .WithMany(r => r.Steps)
                  .HasForeignKey(e => e.ApprovalRequestId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ApprovalRequestId, e.Level }).IsUnique();
        });

        modelBuilder.Entity<Shift>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<ShiftRoster>(entity =>
        {
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.OrgUnitId, e.PeriodStart });
        });

        modelBuilder.Entity<ShiftAssignment>(entity =>
        {
            entity.HasOne(e => e.ShiftRoster)
                  .WithMany(r => r.Assignments)
                  .HasForeignKey(e => e.ShiftRosterId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Shift)
                  .WithMany(s => s.Assignments)
                  .HasForeignKey(e => e.ShiftId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.EmployeeId, e.WorkDate });
        });

        modelBuilder.Entity<CareerPath>(entity =>
        {
            entity.HasMany(e => e.Steps)
                  .WithOne(s => s.CareerPath)
                  .HasForeignKey(s => s.CareerPathId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KeyPosition>(entity =>
        {
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SuccessionPlan>(entity =>
        {
            entity.HasOne(e => e.KeyPosition)
                  .WithMany()
                  .HasForeignKey(e => e.KeyPositionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SuccessorCandidate>(entity =>
        {
            entity.HasOne(e => e.SuccessionPlan)
                  .WithMany(p => p.Candidates)
                  .HasForeignKey(e => e.SuccessionPlanId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InternalVacancy>(entity =>
        {
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Requisition)
                  .WithOne(r => r.InternalVacancy)
                  .HasForeignKey<InternalVacancy>(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"RequisitionId\" IS NOT NULL");
            entity.HasMany(e => e.Applications)
                  .WithOne(a => a.InternalVacancy)
                  .HasForeignKey(a => a.InternalVacancyId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InternalApplication>(entity =>
        {
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Requisition)
                  .WithMany()
                  .HasForeignKey(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.PromotedRecruitmentApplication)
                  .WithMany()
                  .HasForeignKey(e => e.PromotedRecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.InternalVacancyId, e.EmployeeId }).IsUnique();
            // HCM-030 (A6): one channel row per recruitment application.
            entity.HasIndex(e => e.PromotedRecruitmentApplicationId)
                  .IsUnique()
                  .HasFilter("\"PromotedRecruitmentApplicationId\" IS NOT NULL");
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"RequisitionId\" IS NOT NULL");
        });

        modelBuilder.Entity<PublicJobPosting>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"RequisitionId\" IS NOT NULL");
            entity.HasOne(e => e.Requisition)
                  .WithOne(r => r.PublicJobPosting)
                  .HasForeignKey<PublicJobPosting>(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(e => e.Applications)
                  .WithOne(a => a.PublicJobPosting)
                  .HasForeignKey(a => a.PublicJobPostingId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CitizenApplication>(entity =>
        {
            entity.HasIndex(e => e.ReferenceNumber).IsUnique();
            // HCM-030 (A6): one channel row per recruitment application.
            entity.HasIndex(e => e.PromotedRecruitmentApplicationId)
                  .IsUnique()
                  .HasFilter("\"PromotedRecruitmentApplicationId\" IS NOT NULL");
            entity.HasOne(e => e.Requisition)
                  .WithMany()
                  .HasForeignKey(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.PromotedRecruitmentApplication)
                  .WithMany()
                  .HasForeignKey(e => e.PromotedRecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId });
            entity.HasIndex(e => new { e.TenantId, e.NationalId, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"RequisitionId\" IS NOT NULL");
            entity.HasIndex(e => new { e.TenantId, e.NationalIdHash, e.RequisitionId })
                  .IsUnique()
                  .HasFilter("\"RequisitionId\" IS NOT NULL AND \"NationalIdHash\" IS NOT NULL");
            entity.Property(e => e.NationalIdHash).HasMaxLength(64);
            entity.Property(e => e.YearsOfExperience).HasPrecision(4, 1);
            // COM-030 (F2): Email | Sms.
            entity.Property(e => e.NotificationChannel).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<SelectionCommitteeSession>(entity =>
        {
            entity.HasOne(e => e.Requisition)
                  .WithMany()
                  .HasForeignKey(e => e.RequisitionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TenantId, e.RequisitionId, e.CommitteeDate });
        });

        modelBuilder.Entity<SelectionCommitteeMember>(entity =>
        {
            entity.HasOne(e => e.Session)
                  .WithMany(s => s.Members)
                  .HasForeignKey(e => e.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.SessionId, e.EmployeeId }).IsUnique();
        });

        // HCM-028: per-candidate conflicts, votes and decisions (enums stored as int, like the application status).
        modelBuilder.Entity<SelectionCommitteeMemberCoi>(entity =>
        {
            entity.HasOne(e => e.Member)
                  .WithMany(m => m.CoiDeclarations)
                  .HasForeignKey(e => e.MemberId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Application)
                  .WithMany()
                  .HasForeignKey(e => e.ApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.MemberId, e.ApplicationId }).IsUnique();
        });

        modelBuilder.Entity<SelectionCommitteeVote>(entity =>
        {
            entity.HasOne(e => e.Session)
                  .WithMany(s => s.Votes)
                  .HasForeignKey(e => e.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Member)
                  .WithMany()
                  .HasForeignKey(e => e.MemberId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Application)
                  .WithMany()
                  .HasForeignKey(e => e.ApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Comment).HasMaxLength(1000);
            entity.HasIndex(e => new { e.MemberId, e.ApplicationId }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.SessionId });
        });

        modelBuilder.Entity<SelectionCommitteeDecision>(entity =>
        {
            entity.HasOne(e => e.Session)
                  .WithMany(s => s.Decisions)
                  .HasForeignKey(e => e.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Application)
                  .WithMany()
                  .HasForeignKey(e => e.ApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.Rationale).HasMaxLength(2000);
            entity.HasIndex(e => new { e.SessionId, e.ApplicationId }).IsUnique();
        });

        modelBuilder.Entity<RecruitmentAppeal>(entity =>
        {
            entity.HasOne(e => e.RecruitmentApplication)
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.Status });
            entity.Property(e => e.Outcome).HasConversion<string>().HasMaxLength(32);
            // HCM-031 (PLAN-31): result objections reuse the appeal (kind, objected version and paper, corrected mark).
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20).HasDefaultValue(RecruitmentAppealKind.Rejection).HasSentinel((RecruitmentAppealKind)(-1));
            entity.Property(e => e.ObjectionCorrectedScore).HasPrecision(7, 2);
            entity.HasOne<CompetitionResultVersion>()
                  .WithMany()
                  .HasForeignKey(e => e.CompetitionResultVersionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExamCandidate>()
                  .WithMany()
                  .HasForeignKey(e => e.ObjectionExamCandidateId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RecruitmentInterviewSlot>(entity =>
        {
            entity.HasOne(e => e.RecruitmentApplication)
                  .WithMany()
                  .HasForeignKey(e => e.RecruitmentApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.CitizenApplication)
                  .WithMany()
                  .HasForeignKey(e => e.CitizenApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.TenantId, e.RecruitmentApplicationId, e.ScheduledAt });
            // NO ACTION (not RESTRICT): still blocks orphaning a chain, but is checked at statement end,
            // so cascading an application delete across a reschedule chain succeeds.
            entity.HasOne(e => e.RescheduledFromSlot)
                  .WithMany()
                  .HasForeignKey(e => e.RescheduledFromSlotId)
                  .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<RecruitmentInterviewPanelMember>(entity =>
        {
            entity.HasOne(e => e.Slot)
                  .WithMany(s => s.PanelMembers)
                  .HasForeignKey(e => e.SlotId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Employee)
                  .WithMany()
                  .HasForeignKey(e => e.EmployeeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.SlotId, e.EmployeeId }).IsUnique();
        });

        modelBuilder.Entity<WorkflowDefinition>(entity =>
        {
            entity.HasIndex(e => new { e.Code, e.Version }).IsUnique();
            entity.HasIndex(e => new { e.DomainEntityType, e.IsPublished });
            entity.Property(e => e.Code).HasMaxLength(50);
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.DomainEntityType).HasMaxLength(100);
            // PLAN-43: a database default, so the previous tag can still insert a row after a rollback.
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32).HasDefaultValue(WorkflowDefinitionStatus.Draft);
            entity.Property(e => e.RequireDistinctApprovers).HasDefaultValue(false);
            // PLAN-43: publish and return race on one row; the loser gets a concurrency conflict.
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<WorkflowInstance>(entity =>
        {
            entity.HasIndex(e => new { e.EntityType, e.EntityId });
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.DefinitionId);
            entity.Property(e => e.EntityType).HasMaxLength(100);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            // PLAN-44 (G-WF-12): two decisions race on one row; the loser gets a concurrency conflict.
            entity.ConfigureOptimisticConcurrency(this);
            // One running instance per entity. A finished one is outside the filter, so a resubmission after a rejection starts anew.
            entity.HasIndex(e => new { e.TenantId, e.EntityType, e.EntityId })
                .IsUnique()
                .HasFilter("\"Status\" = 'InProgress'")
                .HasDatabaseName(Services.Workflow.WorkflowInstanceInsert.ActiveEntityIndex);
            // One instance per key of a service: the lookup in ExternalApprovalService alone leaves a race open (PLAN-43, deferred).
            entity.HasIndex(e => new { e.TenantId, e.SourceClientId, e.IdempotencyKey })
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL")
                .HasDatabaseName(Services.Workflow.WorkflowInstanceInsert.IdempotencyKeyIndex);
        });

        modelBuilder.Entity<PolicyTemplate>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.Domain, e.Scope });
            entity.Property(e => e.Domain).HasMaxLength(100);
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.SubjectType).HasMaxLength(100);
            entity.Property(e => e.Scope).HasConversion<string>().HasMaxLength(32);
            // PLAN-47: every publication touches its template, so two publications of one template race on this row and the
            // loser gets a concurrency conflict (409).
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<PolicyTemplateVersion>(entity =>
        {
            entity.HasIndex(e => new { e.PolicyTemplateId, e.VersionNumber }).IsUnique();
            entity.HasIndex(e => new { e.Status, e.EffectiveFrom });
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ChangeReason).HasMaxLength(1000);
            entity.Property(e => e.WithdrawsAllRules).HasDefaultValue(false);
            // PLAN-47 (review): every change of a draft updates its version row, so a publication of a draft that changed after it
            // was loaded (or reviewed) is a concurrency conflict (409), not a publication of rules nobody checked.
            entity.ConfigureOptimisticConcurrency(this);
            // PLAN-47 (D-POL-12): one draft per template; no parallel drafts.
            entity.HasIndex(e => e.PolicyTemplateId)
                .IsUnique()
                .HasFilter("\"Status\" = 'Draft'")
                .HasDatabaseName(OneDraftPerTemplateIndex);
            entity.HasOne(e => e.PolicyTemplate)
                  .WithMany(t => t.Versions)
                  .HasForeignKey(e => e.PolicyTemplateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PolicyRule>(entity =>
        {
            entity.HasOne(e => e.PolicyTemplateVersion)
                  .WithMany(v => v.Rules)
                  .HasForeignKey(e => e.PolicyTemplateVersionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.RuleKey).HasMaxLength(100);
            entity.Property(e => e.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<PolicyFactsSchemaEntity>(entity =>
        {
            entity.HasIndex(e => e.Domain).IsUnique();
            entity.Property(e => e.Domain).HasMaxLength(100);
            entity.Property(e => e.SubjectType).HasMaxLength(100);
        });

        modelBuilder.Entity<PolicyEnforcementLedger>(entity =>
        {
            entity.HasIndex(e => new { e.Domain, e.OccurredAt });
            entity.HasIndex(e => new { e.EntityId, e.OccurredAt });
            entity.HasIndex(e => e.CorrelationId);
            entity.Property(e => e.Domain).HasMaxLength(100);
            entity.Property(e => e.Action).HasMaxLength(64);
            entity.Property(e => e.CorrelationId).HasMaxLength(128);
            entity.Property(e => e.FactsHash).HasMaxLength(64);
            entity.Property(e => e.Mode).HasConversion<string>().HasMaxLength(16);
        });

        modelBuilder.Entity<PolicyPublication>(entity =>
        {
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PolicyPublicationKind.Manual);
            entity.Property(e => e.MakerRole).HasMaxLength(100);
            entity.Property(e => e.CheckerRole).HasMaxLength(100);
        });

        modelBuilder.Entity<PolicyVersionEdit>(entity =>
        {
            entity.HasIndex(e => new { e.PolicyTemplateVersionId, e.OccurredAt });
            entity.Property(e => e.Action).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.RuleKey).HasMaxLength(100);
            entity.HasOne<PolicyTemplateVersion>()
                  .WithMany()
                  .HasForeignKey(e => e.PolicyTemplateVersionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PolicySeedApplication>(entity =>
        {
            entity.HasIndex(e => new { e.ChangeSetId, e.PolicyTemplateId }).IsUnique();
            entity.Property(e => e.ChangeSetId).HasMaxLength(100);
            entity.Property(e => e.Outcome).HasMaxLength(20);
            entity.Property(e => e.Digest).HasMaxLength(64);
            entity.HasOne<PolicyTemplate>()
                  .WithMany()
                  .HasForeignKey(e => e.PolicyTemplateId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PolicyWorkflowBinding>(entity =>
        {
            entity.HasIndex(e => new { e.Domain, e.WorkflowCode }).IsUnique();
            entity.Property(e => e.Domain).HasMaxLength(100);
            entity.Property(e => e.WorkflowCode).HasMaxLength(50);
        });

        modelBuilder.Entity<OrgUnitVersion>(entity =>
        {
            entity.HasIndex(e => new { e.OrgUnitId, e.ValidFrom });
            entity.HasIndex(e => new { e.TenantId, e.OrgUnitId, e.ValidFrom });
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.OperationType).HasConversion<string>().HasMaxLength(32);
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JobCatalogEntry>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.JobCode }).IsUnique();
            entity.Property(e => e.JobCode).HasMaxLength(20);
            entity.Property(e => e.TitleAr).HasMaxLength(200);
            entity.Property(e => e.TitleEn).HasMaxLength(200);
            entity.Property(e => e.DescriptionAr).HasMaxLength(2000);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.OccupationalGroup).HasMaxLength(100);
        });

        // PLAN-74 (P-9): one delegation record per request.
        modelBuilder.Entity<DelegationRecord>(entity =>
        {
            entity.ToTable("DelegationRecords");
            entity.HasIndex(e => new { e.TenantId, e.DelegationRequestId }).IsUnique().HasDatabaseName("UX_DelegationRecords_OnePerRequest");
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            entity.Property(e => e.HostOrg).HasMaxLength(DelegationRecord.HostOrgMaxLength);
            entity.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            entity.HasOne(e => e.Employee).WithMany().HasForeignKey(e => e.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        // PLAN-74 (P-6): one hold per promotion request, and one held row per position.
        modelBuilder.Entity<PromotionPositionHold>(entity =>
        {
            entity.ToTable("PromotionPositionHolds");
            entity.HasIndex(e => new { e.TenantId, e.PromotionRequestId }).IsUnique().HasDatabaseName("UX_PromotionPositionHolds_OnePerRequest");
            entity.HasIndex(e => new { e.TenantId, e.FundedPositionId }).IsUnique()
                .HasFilter("\"State\" = 'Held'").HasDatabaseName("UX_PromotionPositionHolds_OneHeldPerPosition");
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            entity.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.PositionCode).HasMaxLength(30);
            entity.Property(e => e.ReleaseReason).HasMaxLength(PromotionPositionHold.ReasonMaxLength);
            entity.HasOne(e => e.FundedPosition).WithMany().HasForeignKey(e => e.FundedPositionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FundedPosition>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.PositionCode, e.BudgetYear }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.Status });
            entity.Property(e => e.PositionCode).HasMaxLength(30);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.CostCenter).HasMaxLength(50);
            entity.Property(e => e.FreezeReason).HasMaxLength(500);
            entity.HasOne(e => e.OrgUnit)
                  .WithMany()
                  .HasForeignKey(e => e.OrgUnitId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.JobCatalogEntry)
                  .WithMany()
                  .HasForeignKey(e => e.JobCatalogEntryId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.OccupantEmployee)
                  .WithMany()
                  .HasForeignKey(e => e.OccupantEmployeeId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EstablishmentChangeRequest>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.RequestNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.Status });
            entity.HasIndex(e => e.TargetEntityId);
            entity.Property(e => e.RequestNumber).HasMaxLength(50);
            entity.Property(e => e.PayloadJson).IsRequired();
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.Property(e => e.DecisionReference).HasMaxLength(100);
            entity.Property(e => e.JustificationNotes).HasMaxLength(500);
            entity.Property(e => e.ChangeType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.HasOne(e => e.LegalSource)
                  .WithMany()
                  .HasForeignKey(e => e.LegalSourceId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EstablishmentChangeLog>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.EntityType, e.EntityId });
            entity.HasIndex(e => e.ChangeRequestId);
            entity.Property(e => e.EntityType).HasMaxLength(64);
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.Property(e => e.DecisionReference).HasMaxLength(100);
            entity.Property(e => e.ChangeType).HasConversion<string>().HasMaxLength(32);
            entity.HasOne(e => e.ChangeRequest)
                  .WithMany()
                  .HasForeignKey(e => e.ChangeRequestId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JobCatalogVersion>(entity =>
        {
            entity.HasIndex(e => new { e.JobCatalogEntryId, e.ValidFrom });
            entity.HasIndex(e => new { e.TenantId, e.JobCatalogEntryId, e.ValidFrom });
            entity.Property(e => e.JobCode).HasMaxLength(20);
            entity.Property(e => e.TitleAr).HasMaxLength(200);
            entity.Property(e => e.TitleEn).HasMaxLength(200);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.OccupationalGroup).HasMaxLength(100);
            entity.Property(e => e.OperationType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.Property(e => e.DecisionReference).HasMaxLength(100);
            entity.HasOne(e => e.JobCatalogEntry)
                  .WithMany()
                  .HasForeignKey(e => e.JobCatalogEntryId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SeparationEffect>(entity =>
        {
            entity.ToTable("SeparationEffects");
            entity.HasIndex(e => e.SeparationRecordId).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            entity.HasIndex(e => e.VacatedPositionId);
            entity.Property(e => e.PreviousEmploymentStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.DecisionNumber).HasMaxLength(64);
        });

        modelBuilder.Entity<Employee>(entity =>
        {
            entity.Property(e => e.RehireEligibility).HasConversion<string>().HasMaxLength(32);
        });

        modelBuilder.Entity<FundedPositionVersion>(entity =>
        {
            entity.HasIndex(e => new { e.FundedPositionId, e.ValidFrom });
            entity.HasIndex(e => new { e.TenantId, e.FundedPositionId, e.ValidFrom });
            entity.HasIndex(e => new { e.TenantId, e.OrgUnitId, e.ValidFrom });
            entity.Property(e => e.PositionCode).HasMaxLength(30);
            entity.Property(e => e.GradeCode).HasMaxLength(20);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.CostCenter).HasMaxLength(50);
            entity.Property(e => e.FreezeReason).HasMaxLength(500);
            entity.Property(e => e.OperationType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.Property(e => e.DecisionReference).HasMaxLength(100);
            entity.HasOne(e => e.FundedPosition)
                  .WithMany()
                  .HasForeignKey(e => e.FundedPositionId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RecruitmentRequisition>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.RequisitionNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.Status });
            entity.HasIndex(e => e.FundedPositionId);
            // HCM-026 (G-11): at most one blocking requisition per funded position (Status is stored as text).
            entity.HasIndex(e => new { e.TenantId, e.FundedPositionId })
                  .IsUnique()
                  .HasFilter("\"Status\" IN ('Draft','PendingApproval','Approved','Published')")
                  .HasDatabaseName("IX_RecruitmentRequisitions_Tenant_Position_Blocking");
            entity.Property(e => e.RequisitionNumber).HasMaxLength(50);
            entity.Property(e => e.JobTitle).HasMaxLength(200);
            entity.Property(e => e.JustificationNotes).HasMaxLength(500);
            entity.Property(e => e.LegalSourceId).HasMaxLength(100);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.MinYearsOfExperience).HasPrecision(4, 1);
            entity.ToTable(t => t.HasCheckConstraint(
                "CK_RecruitmentRequisitions_VacancyCount",
                "\"VacancyCount\" >= 0 AND \"VacancyCount\" <= 1"));
            entity.HasOne(e => e.FundedPosition)
                  .WithMany()
                  .HasForeignKey(e => e.FundedPositionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.LegalSource)
                  .WithMany()
                  .HasForeignKey(e => e.LegalSourceId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.PublishingChannel).HasConversion<string>().HasMaxLength(32);
        });

        modelBuilder.Entity<CodePolicyTemplate>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.EntityKind, e.Scope });
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.EntityKind).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Scope).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.PolicyKey).HasMaxLength(100);
        });

        modelBuilder.Entity<CodePolicyVersion>(entity =>
        {
            entity.HasIndex(e => new { e.CodePolicyTemplateId, e.VersionNumber }).IsUnique();
            entity.HasIndex(e => new { e.Status, e.EffectiveFrom });
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.SequenceReset).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.FallbackPrefix).HasMaxLength(20);
            entity.HasOne(e => e.Template)
                  .WithMany(t => t.Versions)
                  .HasForeignKey(e => e.CodePolicyTemplateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CodePolicyRule>(entity =>
        {
            entity.HasOne(e => e.Template)
                  .WithMany(t => t.Rules)
                  .HasForeignKey(e => e.CodePolicyTemplateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Version)
                  .WithMany()
                  .HasForeignKey(e => e.CodePolicyVersionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.RuleKey).HasMaxLength(100);
            entity.Property(e => e.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<CodeSequenceCounter>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.EntityKind, e.ScopeKey, e.Year }).IsUnique();
            entity.Property(e => e.EntityKind).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ScopeKey).HasMaxLength(256);
        });

        modelBuilder.Entity<CodeIssuance>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.EntityKind, e.Code }).IsUnique();
            entity.HasIndex(e => e.IssuedAt);
            entity.Property(e => e.IssuedByClientId).HasMaxLength(100);
            entity.Property(e => e.EntityKind).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Code).HasMaxLength(128);
            entity.Property(e => e.SequenceScope).HasMaxLength(256);
        });

        modelBuilder.ApplyConfiguration(new Configurations.MasterData.ReferenceCatalogEntryConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.LegislationSourceConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.LegislationKeyArticleConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.LegislationInstrumentLinkConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.LegislationSourceAliasConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.LegalRegimeConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.BenefitPlanConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.ServiceRegimeExceptionConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.EmploymentRegimeTransitionConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Legal.EmployeeRegimeClassificationRequestConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.RecruitmentCompetitionConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionLineConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionPreferenceConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.ExamSessionConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.ExamCandidateConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.ExamMarkerAssignmentConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.ExamScoreConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionResultVersionConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionResultConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionAllocationConfiguration());
        modelBuilder.ApplyConfiguration(new Configurations.Recruitment.CompetitionReserveEntryConfiguration());

        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureFileReferenceOutbox();
        modelBuilder.ConfigureExportJobs();
        modelBuilder.ConfigureImports();
        modelBuilder.Entity<AgencyImportSignature>(entity =>
        {
            // A batch is signed once: the index settles two signatures of one moment.
            entity.HasIndex(s => new { s.TenantId, s.BatchId }).IsUnique();
            entity.HasOne<ImportBatch>().WithMany().HasForeignKey(s => s.BatchId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(s => s.Numbers).HasColumnType("text");
        });
        modelBuilder.ConfigureSignatureRecords();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    /// <summary>
    /// HCM-030 (B1): while set, saves record no <see cref="RecruitmentApplicationEvent"/> rows. For bulk data fixes and
    /// historic links only (the SQL backfill records none either) — candidates are never notified of suppressed changes.
    /// </summary>
    public bool ApplicationEventsSuppressed { get; private set; }

    /// <summary>Suppresses application event recording on this context until the returned scope is disposed.</summary>
    public IDisposable SuppressApplicationEvents()
    {
        var previous = ApplicationEventsSuppressed;
        ApplicationEventsSuppressed = true;
        return new SuppressionScope(this, previous);
    }

    private sealed class SuppressionScope(HRCoreDbContext db, bool previous) : IDisposable
    {
        public void Dispose() => db.ApplicationEventsSuppressed = previous;
    }

    /// <summary>HCM-030 (B1): every save path (sync and async) records the application events of its changes.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RecruitmentApplicationEventRecorder.Record(this);
        // PLAN-57: an attendance day is saved through the month's lock, which the async save takes. No code saves one synchronously.
        if (Database.IsNpgsql() && AttendanceMonthLock.Pending(this).Count > 0)
            throw new InvalidOperationException("An attendance day is saved with SaveChangesAsync (the month's lock is taken there).");
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RecruitmentApplicationEventRecorder.Record(this);

        // PLAN-57: a save that writes an attendance day goes through the month's lock (AttendanceMonthLock), so that a close and a
        // writer cannot pass each other. PostgreSQL only; every async save ends here.
        if (Database.IsNpgsql() && AttendanceMonthLock.Pending(this) is { Count: > 0 } attendanceDays)
        {
            return AttendanceMonthLock.SaveAsync(
                this, attendanceDays, () => base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken), cancellationToken);
        }

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// PLAN-57: the attendance days of this unit of work that an approved correction writes — the one write of a locked day
    /// (<c>AttendanceDayWriter.ApplyApprovedCorrectionAsync</c> names them; <see cref="AttendanceMonthLock"/> exempts them).
    /// </summary>
    internal HashSet<DailyAttendanceRecord> AttendanceCorrectionWrites { get; } = new(ReferenceEqualityComparer.Instance);

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UtcDateTimeNormalization.Apply(this);

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAt = DateTime.UtcNow;
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
