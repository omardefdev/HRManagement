using HRManagement.ServiceDefaults.Tenancy;
using IDCard.Domain.Entities;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace IDCard.Infrastructure.Data;

public class IDCardDbContext : TenantAwareDbContext
{
    public IDCardDbContext(DbContextOptions<IDCardDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext) { }

    public DbSet<CardDesign> CardDesigns => Set<CardDesign>();
    public DbSet<IssuedCard> IssuedCards => Set<IssuedCard>();
    public DbSet<CardRequest> CardRequests => Set<CardRequest>();
    public DbSet<CardDeliveryRecord> CardDeliveryRecords => Set<CardDeliveryRecord>();
    public DbSet<OfficialSealRecord> OfficialSealRecords => Set<OfficialSealRecord>();
    public DbSet<AccessPermission> AccessPermissions => Set<AccessPermission>();
    public DbSet<CardPermissionSet> CardPermissionSets => Set<CardPermissionSet>();
    public DbSet<CardChecklist> CardChecklists => Set<CardChecklist>();
    public DbSet<IntegrationMessageReceipt> IntegrationMessageReceipts => Set<IntegrationMessageReceipt>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CardDesign>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<IssuedCard>(entity =>
        {
            entity.HasKey(e => e.Id);
            // PLAN-63 (P-7): the compensation finds a separation's cards by this marker.
            entity.HasIndex(e => e.RevokedBySeparationId);
            // PLAN-77 (P-5, G-IDA-11): one active card for an employee in an agency, and a serial that never repeats in an agency. The partial
            // index is checked statement by statement: what stops being active is saved before what becomes active.
            entity.HasIndex(e => new { e.TenantId, e.EmployeeId })
                  .IsUnique()
                  .HasFilter("\"Status\" = 0")
                  .HasDatabaseName(Services.CardIssuanceService.OneActiveCardIndex);
            entity.HasIndex(e => new { e.TenantId, e.SerialNumber })
                  .IsUnique()
                  .HasDatabaseName(Services.CardIssuanceService.SerialIndex);
            entity.Property(e => e.RevocationReasonCode).HasMaxLength(32);
            entity.Property(e => e.RevocationReason).HasMaxLength(500);
            entity.Property(e => e.LostReason).HasMaxLength(500);
            entity.Property(e => e.UrgentReportReason).HasMaxLength(500);
            // PLAN-77 (P-7): two steps on one card at once (two revocations, a revocation and the expiry job, a replacement and a loss) never
            // both win: the second is refused, so a card is revoked once with one message.
            entity.ConfigureOptimisticConcurrency(this);

            entity.HasOne(e => e.CardDesign)
                  .WithMany()
                  .HasForeignKey(e => e.CardDesignId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.DeliveryRecord)
                  .WithOne()
                  .HasForeignKey<IssuedCard>(e => e.DeliveryRecordId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(e => e.AccessPermissions)
                  .WithOne(a => a.IssuedCard)
                  .HasForeignKey(a => a.IssuedCardId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CardRequest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CancellationReason).HasMaxLength(500);
            entity.Property(e => e.RejectionReason).HasMaxLength(1000);
            entity.Property(e => e.SubmissionNo).HasDefaultValue(0);
            // PLAN-46: a withdrawal and the outcome of the approval never both win.
            entity.ConfigureOptimisticConcurrency(this);
        });

        // PLAN-46: the sweep of card approvals finds the tenants here, outside row security.
        modelBuilder.Entity<EntityAuditLog>().HasIndex(l => new { l.EntityType, l.TenantId });

        modelBuilder.Entity<CardDeliveryRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ProxyName).HasMaxLength(200);
            entity.Property(e => e.ProxyAuthority).HasMaxLength(500);
        });

        modelBuilder.Entity<CardChecklist>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
            entity.HasIndex(e => new { e.CorrelationId, e.Step }).IsUnique();
        });

        modelBuilder.Entity<OfficialSealRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<AccessPermission>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<CardPermissionSet>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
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
