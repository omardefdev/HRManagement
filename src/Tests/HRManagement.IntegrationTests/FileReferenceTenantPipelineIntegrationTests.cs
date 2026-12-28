using File.Storage.Domain.Enums;
using File.Storage.Infrastructure.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.FileStorage;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// File-reference pipeline per tenant on PostgreSQL: HR.Core's outbox dispatcher, running in a background scope with no
/// tenant, delivers each tenant's Register/Release rows to the real File.Storage host with that row's X-Tenant-ID, so the
/// files become Active (or are released) in their own tenant only; File.Storage's GC, also tenantless, then collects
/// each tenant's orphan uploads (only with all-tenant collection on) and never a file whose Register was delivered.
/// </summary>
[Trait("Category", "Testcontainers")]
public class FileReferenceTenantPipelineIntegrationTests(FileReferenceTenantPipelineFixture fixture)
    : IClassFixture<FileReferenceTenantPipelineFixture>
{
    /// <summary>The agencies of the running test (xUnit makes an instance per test).</summary>
    private readonly List<Guid> _tenants = [];

    [SkippableFact]
    public async Task Background_dispatcher_registers_and_releases_each_tenants_files_in_their_own_tenant()
    {
        Skip.IfNot(fixture.Available, fixture.UnavailableReason);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        _tenants.AddRange([tenantA, tenantB]);
        var fileA = await fixture.ServiceUploadAsync(tenantA);
        var fileB = await fixture.ServiceUploadAsync(tenantB);
        var holderA = $"hr-core:CandidateDocument:{Guid.NewGuid():N}:FileId";
        var holderB = $"hr-core:OfferLetter:{Guid.NewGuid():N}:AcceptanceEvidence";
        // Tenant B naming tenant A's file: File.Storage must not find it in B.
        var crossHolder = $"hr-core:CandidateDocument:{Guid.NewGuid():N}:FileId";

        await EnqueueAsync(tenantA, o => o.EnqueueRegister(fileA, holderA));
        await EnqueueAsync(tenantB, o =>
        {
            o.EnqueueRegister(fileB, holderB);
            o.EnqueueRegister(fileA, crossHolder);
        });

        await using var services = fixture.CreateHrCoreDeliveryServices();
        Assert.Equal(2, await DispatchAsync(services));

        await AssertOutboxAsync(tenantA, holderA, FileReferenceOutboxStatus.Succeeded);
        await AssertOutboxAsync(tenantB, holderB, FileReferenceOutboxStatus.Succeeded);
        var cross = await AssertOutboxAsync(tenantB, crossHolder, FileReferenceOutboxStatus.Pending);
        Assert.Equal(1, cross.Attempt);
        Assert.Contains("404", cross.LastError, StringComparison.Ordinal);

        await AssertFileAsync(tenantA, fileA, FileRecordStatus.Active, referenceCount: 1, holders: [holderA]);
        await AssertFileAsync(tenantB, fileB, FileRecordStatus.Active, referenceCount: 1, holders: [holderB]);
        await using (var files = fixture.CreateFileStorageContext(tenantB))
            Assert.False(await files.Files.AnyAsync(f => f.Id == fileA));

        // Release (e.g. the retention job) travels the same way and frees the file in its tenant.
        await EnqueueAsync(tenantB, o => o.EnqueueRelease(fileB, holderB));
        Assert.Equal(1, await DispatchAsync(services));

        await using (var files = fixture.CreateFileStorageContext(tenantB))
        {
            var record = await files.Files.AsNoTracking()
                .SingleAsync(f => f.Id == fileB);
            Assert.Equal(0, record.ReferenceCount);
            Assert.Equal(FileRecordStatus.PendingPurge, record.Status);
            Assert.False(await files.FileReferences.AnyAsync(r => r.FileId == fileB));
            Assert.True(await files.FilePurgeWorkItems.AnyAsync(p => p.FileId == fileB && p.TenantId == tenantB));
            Assert.All(await files.FileAccessGrants.Where(g => g.FileId == fileB).ToListAsync(), g => Assert.True(g.IsRevoked));
        }

        await AssertFileAsync(tenantA, fileA, FileRecordStatus.Active, referenceCount: 1, holders: [holderA]);
    }

    [SkippableFact]
    public async Task A_registration_answers_the_size_and_the_scan_and_the_sha256_only_when_the_scan_is_clean()
    {
        // PLAN-81 (P-10): the archive writes down what the store says; the scan may rewrite the file, so no checksum before it is clean.
        Skip.IfNot(fixture.Available, fixture.UnavailableReason);
        var tenant = Guid.NewGuid();
        _tenants.Add(tenant);
        var file = await fixture.ServiceUploadAsync(tenant);
        var holder = $"records-archive:DigitalFileRecord:{Guid.NewGuid():N}:FileId";
        await using var services = fixture.CreateHrCoreDeliveryServices();
        using var flow = TenantIdFlow.Enter(tenant);

        async Task<(FileReferenceAnswer Answer, long Size, string? Sha256)> RegisterWhenAsync(string scanStatus)
        {
            await using var files = fixture.CreateFileStorageContext(tenant);
            await files.Files.Where(f => f.Id == file).ExecuteUpdateAsync(s => s.SetProperty(f => f.ScanStatus, scanStatus));
            var kept = await files.Files.AsNoTracking().SingleAsync(f => f.Id == file);
            await using var scope = services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<HttpFileReferenceClient>().RegisterAndReadAsync(file, holder), kept.Size, kept.Sha256);
        }

        var (pending, size, sha) = await RegisterWhenAsync("PendingScan");
        Assert.NotNull(sha);
        Assert.Equal(new FileReferenceAnswer(size, null, "PendingScan"), pending);
        Assert.False(pending.IsClean || pending.IsRefused);
        var (refused, _, _) = await RegisterWhenAsync("Infected");
        Assert.True(refused.IsRefused);
        Assert.Null(refused.Sha256);
        var (clean, _, _) = await RegisterWhenAsync("Clean");
        Assert.Equal(new FileReferenceAnswer(size, sha, "Clean"), clean);
        Assert.True(clean.IsClean);

        // Asked three times with one holder: one reference.
        await AssertFileAsync(tenant, file, FileRecordStatus.Active, referenceCount: 1, holders: [holder]);
    }

    [SkippableFact]
    public async Task Gc_collects_each_tenants_orphan_uploads_but_not_files_whose_register_was_delivered()
    {
        Skip.IfNot(fixture.Available, fixture.UnavailableReason);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        _tenants.AddRange([tenantA, tenantB]);
        var orphanA = await fixture.ServiceUploadAsync(tenantA, "orphan-a.pdf");
        var freshA = await fixture.ServiceUploadAsync(tenantA, "fresh-a.pdf");
        var orphanB = await fixture.ServiceUploadAsync(tenantB, "orphan-b.pdf");
        var usedB = await fixture.ServiceUploadAsync(tenantB, "used-b.pdf");
        var holderB = $"hr-core:CandidateDocument:{Guid.NewGuid():N}:FileId";

        // The holder's Register reaches File.Storage through the fixed dispatcher before GC runs.
        await EnqueueAsync(tenantB, o => o.EnqueueRegister(usedB, holderB));
        await using (var services = fixture.CreateHrCoreDeliveryServices())
            await DispatchAsync(services);
        await AssertOutboxAsync(tenantB, holderB, FileReferenceOutboxStatus.Succeeded);

        await using (var files = fixture.CreateFileStorageContext(null))
        {
            Guid[] old = [orphanA, orphanB, usedB];
            await files.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Files" SET "UploadedAt" = {DateTime.UtcNow.AddHours(-48)} WHERE "Id" = ANY({old})""");
        }

        // The job's scope: File.Storage's own services, no request, no tenant.
        await using (var scope = fixture.FileStorage.Services.CreateAsyncScope())
        {
            var platform = scope.ServiceProvider.GetRequiredService<FilePlatformService>();
            await platform.CollectGarbageAsync();
            await AssertFileStatusAsync(tenantA, orphanA, FileRecordStatus.Pending);
            await AssertFileStatusAsync(tenantB, orphanB, FileRecordStatus.Pending);

            // PLAN-69 (P-5): the job with AllTenants runs the pass inside each agency, a scope of its own each (TenantScope).
            await EachTenantAsync(fixture.FileStorage.Services, [tenantA, tenantB], p => p.CollectGarbageAsync());
            await AssertFileStatusAsync(tenantA, orphanA, FileRecordStatus.PendingPurge);
            await AssertFileStatusAsync(tenantB, orphanB, FileRecordStatus.PendingPurge);
            await AssertFileStatusAsync(tenantA, freshA, FileRecordStatus.Pending);
            await AssertFileStatusAsync(tenantB, usedB, FileRecordStatus.Active);

            await EachTenantAsync(fixture.FileStorage.Services, [tenantA, tenantB], p => p.ProcessPurgeQueueAsync());
        }

        await AssertFileStatusAsync(tenantA, orphanA, FileRecordStatus.Deleted);
        await AssertFileStatusAsync(tenantB, orphanB, FileRecordStatus.Deleted);
        Assert.False(await ObjectExistsAsync(tenantA, orphanA));
        Assert.False(await ObjectExistsAsync(tenantB, orphanB));
        Assert.True(await ObjectExistsAsync(tenantA, freshA));
        Assert.True(await ObjectExistsAsync(tenantB, usedB));
        await AssertFileAsync(tenantB, usedB, FileRecordStatus.Active, referenceCount: 1, holders: [holderB]);
    }

    private async Task AssertFileStatusAsync(Guid tenantId, Guid fileId, string status)
    {
        await using var files = fixture.CreateFileStorageContext(tenantId);
        var record = await files.Files.AsNoTracking().SingleAsync(f => f.Id == fileId);
        Assert.Equal(status, record.Status);
        Assert.Equal(tenantId, record.TenantId);
    }

    private async Task<bool> ObjectExistsAsync(Guid tenantId, Guid fileId)
    {
        await using var files = fixture.CreateFileStorageContext(tenantId);
        var r = await files.Files.AsNoTracking().SingleAsync(f => f.Id == fileId);
        await using var scope = fixture.FileStorage.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFileStorageService>()
            .ExistsAsync(new FileReference(r.Id, r.Bucket, r.ObjectKey, r.MimeType, r.Size, r.Sha256));
    }

    private async Task EnqueueAsync(Guid tenantId, Action<EfFileReferenceOutbox> enqueue)
    {
        await using var db = fixture.CreateHrCoreContext(tenantId);
        enqueue(new EfFileReferenceOutbox(db, new FixedTenant(tenantId)));
        await db.SaveChangesAsync();
    }

    /// <summary>One dispatcher cycle exactly as the hosted job runs it: background scope, advisory lock, HTTP delivery.</summary>
    /// <summary>
    /// The dispatcher job's pass: the leader lock once, then each agency's rows inside that agency (PLAN-69, TenantScope's loop over
    /// the known agencies; here the test's two).
    /// </summary>
    private async Task<int> DispatchAsync(ServiceProvider services)
    {
        await using var leader = fixture.CreateHrCoreContext(null);
        var processed = -1;
        var acquired = await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            leader,
            AdvisoryLockKeys.FileReferenceOutbox,
            async ct =>
            {
                processed = 0;
                foreach (var tenant in _tenants)
                {
                    using (TenantIdFlow.Enter(tenant))
                    {
                        await using var scope = services.CreateAsyncScope();
                        await using var db = fixture.CreateHrCoreContext(tenant);
                        processed += await FileReferenceOutboxDispatcherJob<HRCoreDbContext>.ProcessBatchAsync(
                            db, scope.ServiceProvider.GetRequiredService<HttpFileReferenceClient>(), ct);
                    }
                }
            });
        Assert.True(acquired);
        return processed;
    }

    private async Task<FileReferenceOutboxMessage> AssertOutboxAsync(Guid tenantId, string holderKey, string status)
    {
        await using var db = fixture.CreateHrCoreContext(tenantId);
        var row = await db.FileReferenceOutbox.AsNoTracking().SingleAsync(o => o.HolderKey == holderKey);
        Assert.Equal(status, row.Status);
        Assert.Equal(tenantId, row.TenantId);
        return row;
    }

    private async Task AssertFileAsync(Guid tenantId, Guid fileId, string status, int referenceCount, string[] holders)
    {
        await using var files = fixture.CreateFileStorageContext(tenantId);
        var record = await files.Files.AsNoTracking().SingleAsync(f => f.Id == fileId);
        Assert.Equal(tenantId, record.TenantId);
        Assert.Equal(status, record.Status);
        Assert.Equal(referenceCount, record.ReferenceCount);
        var references = await files.FileReferences.AsNoTracking().Where(r => r.FileId == fileId).ToListAsync();
        Assert.Equal(holders.Order(StringComparer.Ordinal), references.Select(r => r.HolderKey).Order(StringComparer.Ordinal));
        Assert.All(references, r => Assert.Equal(tenantId, r.TenantId));
    }

    private sealed class FixedTenant(Guid tenantId) : HRManagement.SharedKernel.Tenancy.ITenantContext
    {
        public Guid? TenantId { get; } = tenantId;
        public bool IsPlatformOperator => false;
        public Guid RequireTenantId() => tenantId;
    }

    private static async Task EachTenantAsync(IServiceProvider services, Guid[] tenants, Func<FilePlatformService, Task<int>> pass)
    {
        foreach (var tenant in tenants)
        {
            using (HRManagement.ServiceDefaults.TenantIdFlow.Enter(tenant))
            {
                await using var scope = services.CreateAsyncScope();
                await pass(scope.ServiceProvider.GetRequiredService<FilePlatformService>());
            }
        }
    }
}
