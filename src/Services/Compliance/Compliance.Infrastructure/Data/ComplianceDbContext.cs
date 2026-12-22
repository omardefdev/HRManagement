using HRManagement.ServiceDefaults.Tenancy;
using Compliance.Domain.Entities;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Infrastructure.Data;

public class ComplianceDbContext : TenantAwareDbContext
{
    public ComplianceDbContext(DbContextOptions<ComplianceDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext) { }

    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<AuditFinding> AuditFindings => Set<AuditFinding>();
    public DbSet<LegalCase> LegalCases => Set<LegalCase>();
    public DbSet<ComplianceRecommendation> ComplianceRecommendations => Set<ComplianceRecommendation>();
    public DbSet<DisciplinaryAction> DisciplinaryActions => Set<DisciplinaryAction>();
    public DbSet<LegalReferral> LegalReferrals => Set<LegalReferral>();
    public DbSet<ComplaintFollowUp> ComplaintFollowUps => Set<ComplaintFollowUp>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<DsarRequest> DsarRequests => Set<DsarRequest>();
    public DbSet<InvestigationChecklist> InvestigationChecklists => Set<InvestigationChecklist>();
    public DbSet<UnionEngagement> UnionEngagements => Set<UnionEngagement>();
    public DbSet<CollectiveGrievance> CollectiveGrievances => Set<CollectiveGrievance>();
    public DbSet<DisciplinaryInquiry> DisciplinaryInquiries => Set<DisciplinaryInquiry>();
    public DbSet<DisciplinaryAppeal> DisciplinaryAppeals => Set<DisciplinaryAppeal>();
    public DbSet<DisciplinaryCatalogVersion> DisciplinaryCatalogVersions => Set<DisciplinaryCatalogVersion>();
    public DbSet<DisciplinarySanctionType> DisciplinarySanctionTypes => Set<DisciplinarySanctionType>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // TRN-002
        modelBuilder.Entity<UnionEngagement>(e =>
        {
            e.ToTable("UnionEngagements");
            e.HasIndex(x => new { x.TenantId, x.WaveId });
            e.Property(x => x.WaveId).HasMaxLength(64);
            e.Property(x => x.ResolutionStatus).HasMaxLength(32);
        });
        modelBuilder.Entity<CollectiveGrievance>(e =>
        {
            e.ToTable("CollectiveGrievances");
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<DsarRequest>(entity =>
        {
            entity.HasIndex(e => new { e.TenantId, e.Status, e.RequestedAt });
            entity.Property(e => e.RequestType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.DiscoveryPackageJson).HasColumnType("text");
            entity.Property(e => e.SubjectNationalIdHash).HasMaxLength(64);
            entity.HasIndex(e => new { e.TenantId, e.SubjectCitizenApplicationId });
            entity.Property(e => e.Notes).HasMaxLength(2000);
        });

        modelBuilder.Entity<ComplaintFollowUp>(entity =>
        {
            entity.HasOne(e => e.Complaint)
                  .WithMany(c => c.FollowUps)
                  .HasForeignKey(e => e.ComplaintId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ComplianceRecommendation>(entity =>
        {
            entity.HasOne(e => e.Finding)
                  .WithMany(f => f.Recommendations)
                  .HasForeignKey(e => e.FindingId)
                  .OnDelete(DeleteBehavior.Cascade)
                  .IsRequired(false);

            entity.HasOne(e => e.Complaint)
                  .WithMany()
                  .HasForeignKey(e => e.ComplaintId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LegalReferral>(entity =>
        {
            entity.HasOne(e => e.Complaint)
                  .WithMany()
                  .HasForeignKey(e => e.ComplaintId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DisciplinaryAction>(entity =>
        {
            entity.HasOne(e => e.Complaint)
                  .WithMany()
                  .HasForeignKey(e => e.ComplaintId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.RejectionReason).HasMaxLength(1000);
            // PLAN-46: a withdrawal and the outcome of the approval never both win.
            entity.ConfigureOptimisticConcurrency(this);
            // PLAN-75 (P-4): one decision per inquiry.
            entity.HasIndex(e => e.InquiryId).IsUnique().HasFilter("\"InquiryId\" IS NOT NULL");
            // PLAN-75 (P-7): the finality job reads notified decisions by their deadline.
            entity.HasIndex(e => new { e.TenantId, e.DecisionState, e.AppealDeadline });
            entity.Property(e => e.ApprovalWorkflowCode).HasMaxLength(64);
            entity.Property(e => e.ApprovalDeciders).HasMaxLength(400);
            entity.Property(e => e.ExpeditedReason).HasMaxLength(1000);
            entity.Property(e => e.RefusalWitnessOne).HasMaxLength(200);
            entity.Property(e => e.RefusalWitnessTwo).HasMaxLength(200);
            // PLAN-76 (P-6): the frozen effect.
            entity.Property(e => e.EffectSnapshotJson).HasMaxLength(4000);
            entity.Property(e => e.EffectiveSnapshotJson).HasMaxLength(4000);
            entity.HasIndex(e => new { e.TenantId, e.SanctionTypeId });
        });

        // PLAN-75 (P-8): one appeal per decision; a tenant table (ER075_Appeal enables and forces row security).
        modelBuilder.Entity<DisciplinaryAppeal>(entity =>
        {
            entity.ToTable("DisciplinaryAppeals");
            entity.HasIndex(e => e.DisciplinaryActionId).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.DecidedAt });
            entity.Property(e => e.RepresentativeName).HasMaxLength(200);
            entity.Property(e => e.Grounds).HasMaxLength(2000);
            entity.Property(e => e.Reasoning).HasMaxLength(2000);
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-75 (P-4): the inquiry before the decision; a tenant table (ER075_Inquiry enables and forces row security).
        modelBuilder.Entity<DisciplinaryInquiry>(entity =>
        {
            entity.ToTable("DisciplinaryInquiries");
            entity.Property(e => e.Subject).HasMaxLength(300);
            entity.Property(e => e.Conclusion).HasMaxLength(2000);
            entity.HasIndex(e => new { e.TenantId, e.InvestigatorEmployeeId, e.Status });
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-76 (P-4): the catalogue of sanctions, tenant tables (ER076_SanctionCatalog enables and forces row security). One published
        // version per agency and regime; a version's number, and a type's code and rank, are unique in their place.
        modelBuilder.Entity<DisciplinaryCatalogVersion>(entity =>
        {
            entity.ToTable("DisciplinaryCatalogVersions");
            entity.Property(e => e.LegalRegimeId).HasMaxLength(64);
            entity.Property(e => e.Editors).HasMaxLength(400);
            entity.Property(e => e.MonthlyDeductionCapPercent).HasPrecision(5, 2);
            entity.HasIndex(e => new { e.TenantId, e.LegalRegimeId, e.Number }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.LegalRegimeId }).IsUnique()
                .HasFilter("\"State\" = 3")
                .HasDatabaseName("IX_DisciplinaryCatalogVersions_OnePublished");
            entity.HasMany(e => e.Types).WithOne(t => t.CatalogVersion!).HasForeignKey(t => t.CatalogVersionId).OnDelete(DeleteBehavior.Cascade);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<DisciplinarySanctionType>(entity =>
        {
            entity.ToTable("DisciplinarySanctionTypes");
            entity.Property(e => e.Code).HasMaxLength(32);
            entity.Property(e => e.NameAr).HasMaxLength(200);
            entity.Property(e => e.LegalSourceId).HasMaxLength(64);
            entity.Property(e => e.Article).HasMaxLength(64);
            entity.Property(e => e.Str002ExceptionId).HasMaxLength(64);
            entity.Property(e => e.DeductionPercent).HasPrecision(5, 2);
            entity.Property(e => e.SuspensionPayPercent).HasPrecision(5, 2);
            entity.HasIndex(e => new { e.CatalogVersionId, e.Code }).IsUnique();
            entity.HasIndex(e => new { e.CatalogVersionId, e.Rank }).IsUnique();
        });

        // PLAN-46: the sweep of disciplinary approvals finds the tenants here, outside row security.
        modelBuilder.Entity<HRManagement.SharedKernel.Entities.EntityAuditLog>().HasIndex(l => new { l.EntityType, l.TenantId });

        modelBuilder.Entity<Complaint>(entity =>
        {
            entity.Property(e => e.CancellationReason).HasMaxLength(500);
        });

        modelBuilder.Entity<InvestigationChecklist>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
            entity.HasIndex(e => new { e.ComplaintId, e.Step }).IsUnique();
        });

        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();
        modelBuilder.ConfigureExportJobs();
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UtcDateTimeNormalization.Apply(this);

        foreach (var entry in ChangeTracker.Entries<HRManagement.SharedKernel.Entities.BaseEntity>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAt = DateTime.UtcNow;
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}
