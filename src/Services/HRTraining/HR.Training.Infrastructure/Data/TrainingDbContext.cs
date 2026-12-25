using HRManagement.ServiceDefaults.Tenancy;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Services;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Infrastructure.Data;

public class TrainingDbContext : TenantAwareDbContext
{
    public TrainingDbContext(DbContextOptions<TrainingDbContext> options, ITenantContext? tenantContext = null)
        : base(options, tenantContext) { }

    public DbSet<TrainingCourse> TrainingCourses => Set<TrainingCourse>();
    public DbSet<TrainingEnrollment> TrainingEnrollments => Set<TrainingEnrollment>();
    public DbSet<QualificationCode> QualificationCodes => Set<QualificationCode>();
    public DbSet<TrainingResult> TrainingResults => Set<TrainingResult>();
    public DbSet<MissionFile> MissionFiles => Set<MissionFile>();
    public DbSet<TrainingNomination> TrainingNominations => Set<TrainingNomination>();
    public DbSet<TrainingProvider> TrainingProviders => Set<TrainingProvider>();
    public DbSet<TrainingPlan> TrainingPlans => Set<TrainingPlan>();
    public DbSet<ELearningCourse> ELearningCourses => Set<ELearningCourse>();
    public DbSet<CourseModule> CourseModules => Set<CourseModule>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LearningEnrollment> LearningEnrollments => Set<LearningEnrollment>();
    public DbSet<LearningCertificate> LearningCertificates => Set<LearningCertificate>();
    public DbSet<TrainingChecklist> TrainingChecklists => Set<TrainingChecklist>();
    public DbSet<TrainingCertificate> TrainingCertificates => Set<TrainingCertificate>();
    public DbSet<TrainingCertificateCode> TrainingCertificateCodes => Set<TrainingCertificateCode>();
    public DbSet<OrgUnitSnapshot> OrgUnitSnapshots => Set<OrgUnitSnapshot>();
    public DbSet<EmployeeOrgUnitSnapshot> EmployeeOrgUnitSnapshots => Set<EmployeeOrgUnitSnapshot>();
    public DbSet<HRManagement.SharedKernel.Entities.EntityAuditLog> AuditLogs => Set<HRManagement.SharedKernel.Entities.EntityAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<TrainingCourse>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();

            entity.HasOne(e => e.Provider)
                  .WithMany()
                  .HasForeignKey(e => e.ProviderId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(e => e.Enrollments)
                  .WithOne(e => e.Course)
                  .HasForeignKey(e => e.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Nominations)
                  .WithOne(e => e.Course)
                  .HasForeignKey(e => e.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TrainingEnrollment>(entity =>
        {
            entity.Property(e => e.CertificateNo).HasMaxLength(100);
            entity.Property(e => e.CancellationReason).HasMaxLength(500);
            entity.Property(e => e.DirectReason).HasMaxLength(1000);
            entity.ConfigureOptimisticConcurrency(this);
            // PLAN-80 (P-5): one open enrollment (Enrolled, Attended) per agency, course and employee. A completed, failed or cancelled one
            // does not stand in the way of a new one. TrainingEnrollmentService takes the refusal as «already enrolled».
            entity.HasIndex(e => new { e.TenantId, e.CourseId, e.EmployeeId })
                  .IsUnique()
                  .HasFilter("\"Status\" IN (0, 1)")
                  .HasDatabaseName(TrainingEnrollmentRules.OpenIndexName);
            // PLAN-80 (P-10): no relation cascades a delete — and no record is deleted (TrainingRecordGuard).
            entity.HasOne(e => e.Result)
                  .WithOne(e => e.Enrollment)
                  .HasForeignKey<TrainingResult>(e => e.EnrollmentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TrainingChecklist>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OwnerRole).HasMaxLength(64);
            entity.Property(e => e.EvidenceRef).HasMaxLength(256);
            entity.HasIndex(e => new { e.EnrollmentId, e.Step }).IsUnique();
        });

        modelBuilder.Entity<QualificationCode>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<MissionFile>(entity =>
        {
            entity.HasIndex(e => e.EmployeeId);
            // PLAN-80 (P-4): two decisions at once — one wins, the other is refused (ConcurrencyConflictMiddleware).
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<TrainingNomination>(entity =>
        {
            entity.HasIndex(e => new { e.EmployeeId, e.CourseId });
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<TrainingPlan>(entity =>
        {
            entity.HasIndex(e => new { e.Year, e.OrgUnitId });
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<ELearningCourse>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();

            entity.HasMany(e => e.Modules)
                  .WithOne(m => m.ELearningCourse)
                  .HasForeignKey(m => m.ELearningCourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Enrollments)
                  .WithOne(en => en.ELearningCourse)
                  .HasForeignKey(en => en.ELearningCourseId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CourseModule>(entity =>
        {
            entity.HasMany(e => e.Lessons)
                  .WithOne(l => l.CourseModule)
                  .HasForeignKey(l => l.CourseModuleId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LearningEnrollment>(entity =>
        {
            entity.HasIndex(e => new { e.ELearningCourseId, e.EmployeeId }).IsUnique();

            entity.HasOne(e => e.Certificate)
                  .WithOne(c => c.LearningEnrollment)
                  .HasForeignKey<LearningCertificate>(c => c.LearningEnrollmentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LearningCertificate>(entity =>
        {
            entity.HasIndex(e => e.CertificateNo).IsUnique();
        });

        // PLAN-80 (P-8): the one register of certificates (a tenant table), and the global index of their codes (no TenantId column).
        modelBuilder.Entity<TrainingCertificate>(entity =>
        {
            entity.Property(e => e.Code).HasMaxLength(CertificateCode.Length);
            entity.Property(e => e.CourseTitleAr).HasMaxLength(200);
            entity.Property(e => e.CourseCode).HasMaxLength(100);
            entity.Property(e => e.HolderMaskedName).HasMaxLength(200);
            entity.Property(e => e.LegacyNumber).HasMaxLength(100);
            entity.Property(e => e.RevocationReason).HasMaxLength(1000);
            entity.HasIndex(e => e.Code).IsUnique();
            entity.HasIndex(e => new { e.Kind, e.EnrollmentId }).IsUnique();
            entity.HasIndex(e => e.LegacyNumber);
            entity.HasIndex(e => e.EmployeeId);
            entity.ConfigureOptimisticConcurrency(this);
        });

        modelBuilder.Entity<TrainingCertificateCode>(entity =>
        {
            entity.ToTable("TrainingCertificateCodes");
            entity.HasKey(e => e.Code);
            entity.Property(e => e.Code).HasMaxLength(CertificateCode.Length).ValueGeneratedNever();
        });

        modelBuilder.ConfigureMassTransitOutbox();
        modelBuilder.ConfigureIntegrationMessageReceipts();
        // PLAN-69 (P-5): the agencies this service knows (a global table), the registry its system work loops over.
        modelBuilder.ConfigureKnownTenants();
        modelBuilder.ConfigureUtcDateTimeProperties();
        modelBuilder.ConfigureTenantQueryFilters(this);
    }

    /// <summary>PLAN-80 (P-10): a save that deletes a record of the service throws before anything is written.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TrainingRecordGuard.Check(ChangeTracker);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TrainingRecordGuard.Check(ChangeTracker);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
