using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults.Imports;

/// <summary>PLAN-82 (P-5): the two tables of an import, in each service that takes files (HR.Core, Payroll).</summary>
public static class ImportEntityConfiguration
{
    /// <summary>One open batch of a kind in an agency: the index settles two uploads of one moment.</summary>
    public const string OneOpenBatchIndex = "IX_ImportBatches_OneOpen";

    public static void ConfigureImports(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ImportBatch>(entity =>
        {
            entity.ToTable("ImportBatches");
            entity.Ignore(b => b.IsOpen);
            entity.Ignore(b => b.IsMoving);
            entity.HasIndex(b => new { b.TenantId, b.Kind, b.Number }).IsUnique();
            entity.HasIndex(b => new { b.TenantId, b.Kind })
                .IsUnique()
                .HasDatabaseName(OneOpenBatchIndex)
                .HasFilter($"\"Status\" IN ({(int)ImportBatchStatus.Checking}, {(int)ImportBatchStatus.Ready}, {(int)ImportBatchStatus.Applying})");
        });

        modelBuilder.Entity<ImportRow>(entity =>
        {
            entity.ToTable("ImportRows");
            entity.HasOne<ImportBatch>().WithMany().HasForeignKey(r => r.BatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(r => new { r.BatchId, r.Part, r.Number }).IsUnique();
            entity.HasIndex(r => new { r.BatchId, r.Result });
            entity.HasIndex(r => r.TenantId);
            entity.Property(r => r.Content).HasColumnType("text");
            entity.Property(r => r.Notes).HasColumnType("text");
        });
    }
}
