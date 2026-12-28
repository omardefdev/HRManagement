using HRManagement.ServiceDefaults.Tenancy;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Services;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Records.Archive.Infrastructure.Data;

public class ArchiveDbContext : TenantAwareDbContext
{
    public ArchiveDbContext(DbContextOptions<ArchiveDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext) { }

    /// <summary>PLAN-76 (P-9), PLAN-81 (P-4): the index that keeps one item per source in the agency.</summary>
    public const string OnePerSourceIndex = "IX_ArchiveItems_OnePerSource";

    /// <summary>PLAN-81 (P-4): the index that keeps a reference unique in its agency.</summary>
    public const string OneReferencePerAgencyIndex = "IX_ArchiveItems_TenantId_ReferenceNumber";

    /// <summary>PLAN-81 (P-13): the index that keeps one open link request per item.</summary>
    public const string OneOpenLinkRequestIndex = "IX_ArchiveEmployeeLinkRequests_OneOpen";

    public DbSet<ArchiveItem> ArchiveItems => Set<ArchiveItem>();
    public DbSet<PhysicalFileRecord> PhysicalFileRecords => Set<PhysicalFileRecord>();
    public DbSet<DigitalFileRecord> DigitalFileRecords => Set<DigitalFileRecord>();
    public DbSet<LoanRecord> LoanRecords => Set<LoanRecord>();
    public DbSet<ArchiveIndexEntry> ArchiveIndexEntries => Set<ArchiveIndexEntry>();
    public DbSet<DisposalRecord> DisposalRecords => Set<DisposalRecord>();
    public DbSet<DocumentClassification> DocumentClassifications => Set<DocumentClassification>();
    public DbSet<ArchiveChecklist> ArchiveChecklists => Set<ArchiveChecklist>();
    public DbSet<CustodyEvent> CustodyEvents => Set<CustodyEvent>();
    // PLAN-81 (P-13): a request to tie an item to its employee, decided by another person.
    public DbSet<ArchiveEmployeeLinkRequest> ArchiveEmployeeLinkRequests => Set<ArchiveEmployeeLinkRequest>();
    // PLAN-81 (P-6, P-11): the agency's units and each employee's present unit, as the archive hears of them.
    public DbSet<OrgUnitSnapshot> OrgUnitSnapshots => Set<OrgUnitSnapshot>();
    public DbSet<EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots => Set<EmployeeOrgUnitSnapshot>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ArchiveItem>(entity =>
        {
            // PLAN-81 (P-4): HR.Core numbers references per agency, so a reference is unique in its agency.
            entity.HasIndex(e => new { e.TenantId, e.ReferenceNumber }).IsUnique()
                .HasDatabaseName(OneReferencePerAgencyIndex);
            // PLAN-76 (P-9): one item per source in the agency.
            entity.HasIndex(e => new { e.TenantId, e.SourceType, e.SourceId }).IsUnique()
                .HasFilter("\"SourceType\" IS NOT NULL")
                .HasDatabaseName(OnePerSourceIndex);
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId });
            // PLAN-81 (P-12): the list's order, newest first in the agency.
            entity.HasIndex(e => new { e.TenantId, e.CreatedAt });
            entity.Property(e => e.SourceType).HasMaxLength(64);
            entity.Property(e => e.LegalHoldReason).HasMaxLength(500);
            entity.Property(e => e.DisposeCancelReason).HasMaxLength(500);
            entity.Property(e => e.CompletenessAttestation).HasMaxLength(512);

            entity.HasOne(e => e.Classification)
                  .WithMany()
                  .HasForeignKey(e => e.ClassificationId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(e => e.PhysicalFiles)
                  .WithOne(e => e.ArchiveItem)
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.DigitalFiles)
                  .WithOne(e => e.ArchiveItem)
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.LoanRecords)
                  .WithOne(e => e.ArchiveItem)
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.IndexEntries)
                  .WithOne(e => e.ArchiveItem)
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.CustodyEvents)
                  .WithOne(e => e.ArchiveItem)
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArchiveEmployeeLinkRequest>(entity =>
        {
            entity.Property(e => e.Reason).HasMaxLength(ArchiveEmployeeLinkRequest.TextMaxLength);
            entity.Property(e => e.DecisionNote).HasMaxLength(ArchiveEmployeeLinkRequest.TextMaxLength);
            // PLAN-81 (P-13): one open request per item.
            entity.HasIndex(e => e.ArchiveItemId).IsUnique()
                  .HasFilter("\"Status\" = 0")
                  .HasDatabaseName(OneOpenLinkRequestIndex);
            entity.HasIndex(e => new { e.TenantId, e.Status });
            entity.HasOne(e => e.ArchiveItem)
                  .WithMany()
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DisposalRecord>(entity =>
        {
            entity.HasOne(e => e.ArchiveItem)
                  .WithMany()
                  .HasForeignKey(e => e.ArchiveItemId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DocumentClassification>(entity =>
        {
            // PLAN-76 (P-9): a code is unique in its agency (each agency ensures its own «investigation-case»).
            entity.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
            entity.Property(e => e.RetentionCode).HasMaxLength(64);
        });

        modelBuilder.Entity<ArchiveChecklist>(entity =>
        {
            entity.HasIndex(e => new { e.CorrelationId, e.Step }).IsUnique();
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
        });

        modelBuilder.Entity<CustodyEvent>(entity =>
        {
            entity.Property(e => e.Action).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(ArchiveEvidenceRules.EvidenceMaxLength);
            entity.HasIndex(e => new { e.ArchiveItemId, e.OccurredAt });
        });

        modelBuilder.ConfigureExportJobs();
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();
        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }
}
