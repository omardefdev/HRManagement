using HRManagement.ServiceDefaults.Tenancy;
using HR.Health.Domain.Entities;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Infrastructure.Data;

public class HealthDbContext : TenantAwareDbContext
{
    /// <summary>PLAN-79 (P-6): the stored column of an insurance card's provider key (InsuranceLifecycleRules.ProviderKey).</summary>
    public const string ProviderKeyColumn = "ProviderKey";

    private readonly bool _protectClinicalFields;

    public HealthDbContext(DbContextOptions<HealthDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext)
    {
        // PLAN-79 (P-9): only the host's contexts protect the clinical fields; the migrator's, the design-time factory's and a test's
        // read and write what they are given (their options carry no ClinicalFieldProtectionExtension, so EF builds them another model).
        _protectClinicalFields = ClinicalFieldProtection.IsEnabledFor(options);
    }

    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<MedicalConsent> MedicalConsents => Set<MedicalConsent>();
    public DbSet<EmergencyOverride> EmergencyOverrides => Set<EmergencyOverride>();
    public DbSet<MedicalCommittee> MedicalCommittees => Set<MedicalCommittee>();
    public DbSet<MedicalCommitteeMember> MedicalCommitteeMembers => Set<MedicalCommitteeMember>();
    public DbSet<MedicalCommitteeAttendance> MedicalCommitteeAttendance => Set<MedicalCommitteeAttendance>();
    public DbSet<MedicalCommitteeReport> MedicalCommitteeReports => Set<MedicalCommitteeReport>();
    public DbSet<PeriodicMedicalCheck> PeriodicMedicalChecks => Set<PeriodicMedicalCheck>();
    public DbSet<InsuranceCard> InsuranceCards => Set<InsuranceCard>();
    public DbSet<HealthStatusEntry> HealthStatusEntries => Set<HealthStatusEntry>();
    public DbSet<MedicalRecommendation> MedicalRecommendations => Set<MedicalRecommendation>();
    public DbSet<HealthRetirementRecord> HealthRetirementRecords => Set<HealthRetirementRecord>();
    public DbSet<InsuranceContract> InsuranceContracts => Set<InsuranceContract>();
    public DbSet<WorkplaceAccident> WorkplaceAccidents => Set<WorkplaceAccident>();
    public DbSet<SafetyInspection> SafetyInspections => Set<SafetyInspection>();
    public DbSet<FirstAidTrainingRecord> FirstAidTrainingRecords => Set<FirstAidTrainingRecord>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<OrgUnitSnapshot> OrgUnitSnapshots => Set<OrgUnitSnapshot>();
    public DbSet<EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots => Set<EmployeeOrgUnitSnapshot>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();

        modelBuilder.Entity<MedicalRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CancellationReason).HasMaxLength(500);

            entity.HasMany(e => e.CommitteeReports)
                  .WithOne(r => r.MedicalRecord)
                  .HasForeignKey(r => r.MedicalRecordId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // PLAN-78 (P-4): a consent is a record of its own, written once; only its withdrawal changes it (MedicalWriteOnceGuard).
        modelBuilder.Entity<MedicalConsent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Purpose).HasMaxLength(MedicalConsent.PurposeMaxLength).IsRequired();
            entity.Property(e => e.Reference).HasMaxLength(MedicalConsent.ReferenceMaxLength);
            entity.Property(e => e.RecordedByName).HasMaxLength(MedicalConsent.NameMaxLength);
            entity.Property(e => e.WithdrawnByName).HasMaxLength(MedicalConsent.NameMaxLength);
            entity.Property(e => e.WithdrawalReason).HasMaxLength(MedicalConsent.ReasonMaxLength);
            entity.HasIndex(e => e.MedicalRecordId);
            // One carried-over consent per record: the migration's data step adds nothing on a second run.
            entity.HasIndex(e => e.MedicalRecordId, "UX_MedicalConsents_OneCarriedOverPerRecord")
                  .IsUnique()
                  .HasFilter("\"Origin\" = 1");
            entity.HasOne(e => e.MedicalRecord)
                  .WithMany(r => r.Consents)
                  .HasForeignKey(e => e.MedicalRecordId)
                  .OnDelete(DeleteBehavior.Restrict);
            // Two clinicians may withdraw one consent at once: one wins, the other is refused.
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-78 (P-6): a committee and its members; one open membership per user in a committee.
        modelBuilder.Entity<MedicalCommittee>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(MedicalCommittee.NameMaxLength).IsRequired();
            entity.Property(e => e.FormedByName).HasMaxLength(MedicalCommitteeMember.NameMaxLength);
            entity.HasMany(e => e.Members)
                  .WithOne(m => m.Committee)
                  .HasForeignKey(m => m.CommitteeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<MedicalCommitteeMember>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserName).HasMaxLength(MedicalCommitteeMember.NameMaxLength);
            entity.Property(e => e.ConfirmedByName).HasMaxLength(MedicalCommitteeMember.NameMaxLength);
            entity.Property(e => e.RemovedByName).HasMaxLength(MedicalCommitteeMember.NameMaxLength);
            entity.HasIndex(e => new { e.CommitteeId, e.UserId }, "UX_MedicalCommitteeMembers_OneOpenPerUser")
                  .IsUnique()
                  .HasFilter("\"RemovedAt\" IS NULL");
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<MedicalCommitteeReport>(entity =>
        {
            entity.HasKey(e => e.Id);
            // PLAN-78 (P-7): the new columns are nullable or have a database default (the previous release still writes a report).
            entity.Property(e => e.Status).HasDefaultValue(HR.Health.Domain.Enums.MedicalCommitteeReportStatus.Draft).HasSentinel((HR.Health.Domain.Enums.MedicalCommitteeReportStatus)(-1));
            entity.Property(e => e.IssuedBeforeGovernance).HasDefaultValue(false);
            entity.Property(e => e.CompensationAmount).HasPrecision(18, 2);
            entity.Property(e => e.CompensationLegalReference).HasMaxLength(MedicalCommitteeReport.LegalReferenceMaxLength);
            entity.Property(e => e.DecidedByName).HasMaxLength(MedicalCommitteeReport.NameMaxLength);
            entity.HasIndex(e => e.CommitteeId);
            entity.HasIndex(e => e.Status);
            // PLAN-78 (P-10): one revision at a time — an original takes no second revision while one is not rejected.
            entity.HasIndex(e => e.RevisesReportId, "UX_MedicalCommitteeReports_OneOpenRevision")
                  .IsUnique()
                  .HasFilter("\"RevisesReportId\" IS NOT NULL AND \"Status\" <> 3");
            entity.HasMany(e => e.Attendance)
                  .WithOne(a => a.Report)
                  .HasForeignKey(a => a.ReportId)
                  .OnDelete(DeleteBehavior.Restrict);
            // The maker, the members, the chair and the director act on one report: the one who loses is refused by a message.
            entity.ConfigureOptimisticConcurrency(this);

            entity.HasMany(e => e.Recommendations)
                  .WithOne(r => r.Report)
                  .HasForeignKey(r => r.ReportId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PeriodicMedicalCheck>(entity =>
        {
            entity.HasKey(e => e.Id);
            // PLAN-79 (P-6): cancelled, never deleted; two clinicians may act on one check at once — one wins, the other is refused.
            entity.Property(e => e.IsCancelled).HasDefaultValue(false);
            entity.Property(e => e.CancellationReason).HasMaxLength(HR.Health.Domain.Services.HealthRecordCancellation.ReasonMaxLength);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<InsuranceCard>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CancellationReason).HasMaxLength(500);
            entity.Property(e => e.SuspensionReason).HasMaxLength(HR.Health.Domain.Services.InsuranceLifecycleRules.ReasonMaxLength);

            entity.HasOne(e => e.InsuranceContract)
                  .WithMany()
                  .HasForeignKey(e => e.InsuranceContractId)
                  .OnDelete(DeleteBehavior.SetNull);

            // PLAN-79 (P-6, G-TBH-10): one active card per agency, employee and provider (a card with no provider is one provider). The
            // provider's key is a stored column the database computes, so the previous release writes a card without knowing it; the
            // partial unique index is the guarantee, checked statement by statement.
            entity.Property<string>(ProviderKeyColumn)
                  .HasColumnType("text")
                  .HasComputedColumnSql(HR.Health.Domain.Services.InsuranceLifecycleRules.ProviderKeySql, stored: true);
            entity.HasIndex(nameof(InsuranceCard.TenantId), nameof(InsuranceCard.EmployeeId), ProviderKeyColumn)
                  .HasDatabaseName("UX_InsuranceCards_OneActivePerProvider")
                  .IsUnique()
                  .HasFilter("\"Status\" = 1 AND NOT \"IsCancelled\"");
            // The holder, the separation's party and the compensation may act on one card at once: one wins, the other is refused.
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<HealthStatusEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            // PLAN-79 (review): two clinicians may edit one entry at once — one wins, the other is refused.
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<MedicalRecommendation>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        // PLAN-78 (P-5): one override per recommendation, saved with it; its review is written once (MedicalWriteOnceGuard).
        modelBuilder.Entity<EmergencyOverride>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Reason).IsRequired();
            entity.Property(e => e.UsedByName).HasMaxLength(EmergencyOverride.NameMaxLength);
            entity.Property(e => e.ReviewedByName).HasMaxLength(EmergencyOverride.NameMaxLength);
            entity.HasIndex(e => e.RecommendationId).IsUnique();
            entity.HasIndex(e => e.ReviewDueAt);
            entity.HasOne(e => e.Recommendation)
                  .WithMany()
                  .HasForeignKey(e => e.RecommendationId)
                  .OnDelete(DeleteBehavior.Restrict);
            // Two clinicians may review one override at once: one wins, the other is refused.
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<HealthRetirementRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReportId);
            // PLAN-79 (review): two clinicians, or a clinician and the committee's revision, may change one file at once — one wins.
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-78 (P-7): one presence and vote per member and report, written once (MedicalWriteOnceGuard).
        modelBuilder.Entity<MedicalCommitteeAttendance>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserName).HasMaxLength(MedicalCommitteeMember.NameMaxLength);
            entity.HasIndex(e => new { e.ReportId, e.UserId }).IsUnique();
        });

        modelBuilder.Entity<InsuranceContract>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.IsCancelled).HasDefaultValue(false);
            entity.Property(e => e.CancellationReason).HasMaxLength(HR.Health.Domain.Services.HealthRecordCancellation.ReasonMaxLength);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<WorkplaceAccident>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.EmployeeId);
            entity.HasIndex(e => e.AccidentDate);
            entity.Property(e => e.IsCancelled).HasDefaultValue(false);
            entity.Property(e => e.CancellationReason).HasMaxLength(HR.Health.Domain.Services.HealthRecordCancellation.ReasonMaxLength);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<SafetyInspection>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.InspectionDate);
        });

        modelBuilder.Entity<FirstAidTrainingRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.EmployeeId);
        });

        // PLAN-79 (P-9, D-TBH-4): every clinical field of ClinicalDataCatalog is a text column (a protected value is longer than its text;
        // the limit stays in the input model) and, in the host's contexts, goes through the converter: the code reads the text, the
        // database stores a protected value. Nothing searches or sorts by one.
        foreach (var clinical in HR.Health.Domain.Services.ClinicalDataCatalog.Entities)
        {
            foreach (var field in clinical.ClinicalFields)
            {
                var property = modelBuilder.Entity(clinical.EntityType).Property(field);
                property.HasColumnType("text");
                property.Metadata.SetMaxLength(null);
                if (_protectClinicalFields)
                    property.HasConversion(ClinicalFieldProtection.Converter);
            }
        }

        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        MedicalWriteOnceGuard.Check(ChangeTracker);
        UtcDateTimeNormalization.Apply(this);

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAt = DateTime.UtcNow;

            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = DateTime.UtcNow;
                entry.Entity.UpdatedAt = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
