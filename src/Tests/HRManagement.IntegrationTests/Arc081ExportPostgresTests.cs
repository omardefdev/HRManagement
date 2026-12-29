using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Exports;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.ExportJobs;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>The files of the export jobs, in memory: a test writes none beside the service's sources.</summary>
internal sealed class Arc081Artifacts : IExportArtifactStore
{
    public ConcurrentDictionary<string, byte[]> Files { get; } = new();

    public async Task<ExportArtifactRef> SaveAsync(Guid tenantId, Guid jobId, string fileName, string contentType, Stream content, long contentLength,
        CancellationToken cancellationToken = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Files[$"{jobId:N}/{fileName}"] = copy.ToArray();
        return new ExportArtifactRef(Guid.NewGuid(), $"{jobId:N}/{fileName}", contentType, fileName);
    }

    public Task<Stream> OpenReadAsync(ExportArtifactRef reference, CancellationToken cancellationToken = default) =>
        Files.TryGetValue(reference.RelativePath, out var file) ? Task.FromResult<Stream>(new MemoryStream(file)) : throw new FileNotFoundException("missing");

    public Task DeleteAsync(ExportArtifactRef reference, CancellationToken cancellationToken = default)
    {
        Files.TryRemove(reference.RelativePath, out _);
        return Task.CompletedTask;
    }

    /// <summary>A CSV's lines without its mark, the heading first.</summary>
    public static string[] Lines(byte[] csv)
    {
        Assert.Equal(Encoding.UTF8.GetPreamble(), csv[..3]);
        return Encoding.UTF8.GetString(csv[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }
}

/// <summary>
/// PLAN-81 (P-14) on PostgreSQL under the application's role: the inventory's job — the list's filters and order, names fifty at a time, one
/// file or a ZIP of them, a cancel and a lost lease in the middle of it, a failure that says why, and a download that ends.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081ExportPostgresTests(PostgreSqlFixture fixture)
{
    private readonly Arc081Artifacts _artifacts = new();
    private readonly Names _names = new();
    private readonly ExportJobOptions _options = new() { ChunkSize = 50 };
    private readonly Guid _user = Guid.NewGuid();
    private string _app = string.Empty;

    /// <summary>HR.Core's names, with a hook at each request: what happens while a job runs.</summary>
    private sealed class Names : IHrCoreLookupClient
    {
        public List<int> Batches { get; } = [];

        public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;

        public HashSet<Guid> Unknown { get; } = [];

        public async Task<IReadOnlyList<HrCoreLookupItem>> GetEmployeesByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken ct = default)
        {
            Batches.Add(ids.Count);
            await Meanwhile();
            return [.. ids.Where(id => !Unknown.Contains(id)).Select(id => new HrCoreLookupItem(id, "موظف " + id.ToString("N")[..6], "فرع حلب"))];
        }

        public Task<IReadOnlyList<HrCoreLookupItem>> GetOrgUnitsByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static ClaimsPrincipal User(Guid id, params Claim[] extra) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, HrManagementRoles.RecordsArchive), .. extra],
            "test", ClaimTypes.Name, ClaimTypes.Role));

    private async Task<T> WithAsync<T>(Func<ArchiveExportJobService, ArchiveDbContext, Task<T>> work)
    {
        await using var db = Arc081Pg.Archive(_app);
        return await work(new ArchiveExportJobService(db, Mock.Of<IPublishEndpoint>(), _artifacts, _names, Options.Create(_options),
            NullLogger<ArchiveExportJobService>.Instance, new Msg040FixedTenant(Arc081Pg.Agency)), db);
    }

    private Task<Guid> AskAsync(ArchiveItemFilter filter, ClaimsPrincipal? user = null) => WithAsync(async (jobs, _) =>
    {
        var (id, error) = await jobs.EnqueueInventoryAsync(filter, user ?? User(_user));
        Assert.True(id is not null, error);
        return id!.Value;
    });

    private Task RunAsync(Guid job) => WithAsync(async (jobs, _) =>
    {
        await jobs.ProcessAsync(job);
        return true;
    });

    private Task<ExportJob> JobAsync(Guid job) => WithAsync((_, db) => db.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == job));

    private Task<int> SetAsync(Guid job, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<ExportJob>> set) =>
        WithAsync((_, db) => db.ExportJobs.Where(j => j.Id == job).ExecuteUpdateAsync(set));

    /// <summary>The items, twenty of each moment, so moments cross the chunks; every third is of another source.</summary>
    private async Task<List<ArchiveItem>> SeedAsync(int count)
    {
        (_, _app) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, "export", o => new ArchiveDbContext(o));
        var start = new DateTime(2020, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        var items = Enumerable.Range(0, count).Select(n => new ArchiveItem
        {
            TenantId = Arc081Pg.Agency,
            Title = $"عنصر {n}",
            ReferenceNumber = $"ARC-X-{n:D4}",
            EmployeeId = Guid.NewGuid(),
            SourceType = n % 3 == 0 ? "hire" : "leave-approval",
            SourceId = Guid.NewGuid(),
            CreatedAt = start.AddDays(n / 20)
        }).ToList();
        await WithAsync(async (_, db) =>
        {
            db.ArchiveItems.AddRange(items);
            return await db.SaveChangesAsync();
        });
        return items;
    }

    [SkippableFact]
    public async Task The_file_is_what_the_list_finds_in_the_lists_order_and_above_the_limit_a_zip()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var items = await SeedAsync(190);
        var filter = new ArchiveItemFilter { SourceType = "leave-approval", Page = 3, PageSize = 7 };
        var listed = await WithAsync((_, db) => db.ArchiveItems.Matching(filter).NewestFirst().Select(i => i.ReferenceNumber).ToListAsync());
        Assert.Equal(items.Count(i => i.SourceType == "leave-approval"), listed.Count);
        _names.Unknown.Add(items.Single(i => i.ReferenceNumber == listed[0]).EmployeeId!.Value);

        // While it runs an item is archived: it moves no line and is not in the file.
        var added = 0;
        _names.Meanwhile = async () =>
        {
            if (Interlocked.Increment(ref added) == 1)
                await WithAsync(async (_, db) =>
                {
                    db.ArchiveItems.Add(new ArchiveItem { TenantId = Arc081Pg.Agency, Title = "جديد", ReferenceNumber = "ARC-NEW", SourceType = "leave-approval", SourceId = Guid.NewGuid() });
                    return await db.SaveChangesAsync();
                });
        };
        var one = await AskAsync(filter);
        await RunAsync(one);

        var done = await JobAsync(one);
        Assert.Equal((ExportJobStatus.Completed, listed.Count, listed.Count, "archive-inventory.csv"), (done.Status, done.ProcessedCount, done.TotalCount, done.ResultFileName));
        var lines = Arc081Artifacts.Lines(Assert.Single(_artifacts.Files).Value);
        Assert.Equal(ArchiveInventoryCsv.Header, lines[0]);
        Assert.Equal(listed, lines.Skip(1).Select(l => l.Split(',')[0]));
        Assert.Equal(ArchiveInventoryCsv.UnknownEmployeeAr, lines[1].Split(',')[3]);
        Assert.All(lines.Skip(2), l => Assert.Equal(("موظف ", "فرع حلب"), (l.Split(',')[3][..5], l.Split(',')[4])));
        Assert.All(_names.Batches, size => Assert.InRange(size, 1, 50));
        Assert.Equal(listed.Count, _names.Batches.Sum());

        // The same rows above the limit: consecutive files in one ZIP, nothing lost between them.
        _artifacts.Files.Clear();
        await WithAsync((_, db) => db.ArchiveItems.Where(i => i.ReferenceNumber == "ARC-NEW").ExecuteDeleteAsync());
        _options.InventoryRowsPerFile = 60;
        var many = await AskAsync(filter);
        await RunAsync(many);
        Assert.Equal((ExportJobStatus.Completed, "archive-inventory.zip", "application/zip"), ((await JobAsync(many)).Status, (await JobAsync(many)).ResultFileName, (await JobAsync(many)).ResultContentType));
        using var zip = new ZipArchive(new MemoryStream(Assert.Single(_artifacts.Files).Value));
        var parts = new List<string[]>();
        foreach (var entry in zip.Entries)
        {
            using var copy = new MemoryStream();
            await using (var content = entry.Open())
                await content.CopyToAsync(copy);
            parts.Add(Arc081Artifacts.Lines(copy.ToArray()));
        }

        Assert.Equal([60, 60, listed.Count - 120], parts.Select(p => p.Length - 1));
        Assert.All(parts, p => Assert.Equal(ArchiveInventoryCsv.Header, p[0]));
        Assert.Equal(listed, parts.SelectMany(p => p.Skip(1)).Select(l => l.Split(',')[0]));
    }

    [SkippableFact]
    public async Task A_cancel_a_lost_lease_and_names_that_cannot_be_read_end_a_job_without_a_file()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await SeedAsync(120);

        // Cancelled while it runs: it stops at its next chunk.
        var cancelled = await AskAsync(new ArchiveItemFilter());
        _names.Meanwhile = async () => Assert.True(await WithAsync((jobs, _) => jobs.CancelAsync(cancelled, User(_user))));
        await RunAsync(cancelled);
        Assert.Equal(ExportJobStatus.Cancelled, (await JobAsync(cancelled)).Status);
        Assert.Single(_names.Batches);
        // It cannot be cancelled twice, and another user never could.
        _names.Meanwhile = () => Task.CompletedTask;
        Assert.False(await WithAsync((jobs, _) => jobs.CancelAsync(cancelled, User(_user))));
        var waiting = await AskAsync(new ArchiveItemFilter());
        Assert.False(await WithAsync((jobs, _) => jobs.CancelAsync(waiting, User(Guid.NewGuid()))));
        Assert.True(await WithAsync((jobs, _) => jobs.CancelAsync(waiting, User(_user))));
        await RunAsync(waiting);
        Assert.Equal(ExportJobStatus.Cancelled, (await JobAsync(waiting)).Status);

        // Taken over by another worker while it runs: the first writes nothing over the second's.
        var lost = await AskAsync(new ArchiveItemFilter());
        _names.Meanwhile = () => SetAsync(lost, s => s.SetProperty(j => j.LeaseOwner, "another"));
        await RunAsync(lost);
        Assert.Equal((ExportJobStatus.Running, "another"), ((await JobAsync(lost)).Status, (await JobAsync(lost)).LeaseOwner));

        // HR.Core does not answer: the job says so, in words that name nobody.
        _names.Meanwhile = () => throw new HttpRequestException("no route to hr-core");
        var failed = await AskAsync(new ArchiveItemFilter());
        await RunAsync(failed);
        Assert.Equal((ExportJobStatus.Failed, ArchiveExportJobService.NamesUnavailableMessage), ((await JobAsync(failed)).Status, (await JobAsync(failed)).Error));
        Assert.Empty(_artifacts.Files);

        // A worker died: its message comes again, waits for the lease to lapse, and the job is done.
        _names.Meanwhile = () => Task.CompletedTask;
        _options.LeaseSeconds = 1;
        var died = await AskAsync(new ArchiveItemFilter());
        var lapses = DateTime.UtcNow.AddSeconds(2);
        await SetAsync(died, s => s.SetProperty(j => j.Status, ExportJobStatus.Running).SetProperty(j => j.LeaseOwner, "dead").SetProperty(j => j.LeaseUntil, lapses));
        await RunAsync(died);
        Assert.True(DateTime.UtcNow >= lapses);
        Assert.Equal((ExportJobStatus.Completed, 120), ((await JobAsync(died)).Status, (await JobAsync(died)).ProcessedCount));
        // Run once more — the same message again — it changes nothing.
        var before = await JobAsync(died);
        await RunAsync(died);
        Assert.Equal((before.CompletedAt, before.ResultFileId), ((await JobAsync(died)).CompletedAt, (await JobAsync(died)).ResultFileId));
    }

    [SkippableFact]
    public async Task A_file_is_its_owners_while_it_lasts_and_while_his_reach_is_the_same()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var items = await SeedAsync(3);
        var (branch, other) = (Guid.NewGuid(), Guid.NewGuid());
        await WithAsync(async (_, db) =>
        {
            db.OrgUnitSnapshots.AddRange(
                new OrgUnitSnapshot { Id = branch, TenantId = Arc081Pg.Agency, Code = "B1", NameAr = "B1", MaterializedPath = $"/{branch:D}/" },
                new OrgUnitSnapshot { Id = other, TenantId = Arc081Pg.Agency, Code = "B2", NameAr = "B2", MaterializedPath = $"/{other:D}/" });
            db.EmployeeOrgUnitSnapshots.AddRange(
                new EmployeeOrgUnitSnapshot { TenantId = Arc081Pg.Agency, EmployeeId = items[0].EmployeeId!.Value, PrimaryOrgUnitId = branch },
                new EmployeeOrgUnitSnapshot { TenantId = Arc081Pg.Agency, EmployeeId = items[1].EmployeeId!.Value, PrimaryOrgUnitId = other });
            return await db.SaveChangesAsync();
        });
        ClaimsPrincipal Clerk(Guid unit) => User(_user, new Claim(ClaimTypes.Role, HrManagementRoles.BranchManager), new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, unit.ToString()));
        Task<ArchiveExportFile?> OpenAsync(Guid job, ClaimsPrincipal user) => WithAsync((jobs, _) => jobs.OpenDownloadAsync(job, user));

        var job = await AskAsync(new ArchiveItemFilter(), Clerk(branch));
        Assert.Equal((ArchiveExportJobService.NotReadyMessage, false), ((await OpenAsync(job, Clerk(branch)))!.Refusal, (await OpenAsync(job, Clerk(branch)))!.IsReady));
        await RunAsync(job);

        // A branch clerk's file: his branch alone. An item of another branch, or of an employee of no known unit, is not in it.
        Assert.Equal([items[0].ReferenceNumber], Arc081Artifacts.Lines(_artifacts.Files.Single().Value).Skip(1).Select(l => l.Split(',')[0]));
        Assert.NotNull((await OpenAsync(job, Clerk(branch)))!.Content);
        // Moved to another branch, he does not take the first one's file with him; another user has no such job.
        Assert.Equal(ArchiveExportJobService.ScopeChangedMessage, (await OpenAsync(job, Clerk(other)))!.Refusal);
        Assert.Null(await OpenAsync(job, User(Guid.NewGuid())));

        // A central user's file is refused to him once he is a branch's; his own reach made wider refuses nothing.
        var wide = await AskAsync(new ArchiveItemFilter());
        await RunAsync(wide);
        Assert.Equal(3, (await JobAsync(wide)).ProcessedCount);
        Assert.Equal(ArchiveExportJobService.ScopeChangedMessage, (await OpenAsync(wide, Clerk(branch)))!.Refusal);
        Assert.NotNull((await OpenAsync(job, User(_user)))!.Content);

        // Expired, and lost with its container.
        var past = DateTime.UtcNow.AddSeconds(-1);
        await SetAsync(wide, s => s.SetProperty(j => j.ExpiresAt, past));
        Assert.Equal((ArchiveExportJobService.ExpiredMessage, true), ((await OpenAsync(wide, User(_user)))!.Refusal, (await OpenAsync(wide, User(_user)))!.IsReady));
        _artifacts.Files.Clear();
        Assert.Equal(ArchiveExportJobService.GoneMessage, (await OpenAsync(job, Clerk(branch)))!.Refusal);
    }
}
