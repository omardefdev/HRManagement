using System.Security.Claims;
using System.Text.Json;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Exports;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.OrgScope;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.ExportJobs;

/// <summary>A finished job's file, or the sentence that refuses it (<see cref="IsReady"/> tells a job that is not finished from a file that is gone).</summary>
public sealed record ArchiveExportFile(Stream? Content, string? FileName, string? ContentType, string? Refusal, bool IsReady = true);

public interface IArchiveExportJobService
{
    Task<(Guid? JobId, string? Error)> EnqueueInventoryAsync(ArchiveItemFilter filter, ClaimsPrincipal user, CancellationToken ct = default);

    /// <summary>The user's own jobs: another user's does not exist for him.</summary>
    IQueryable<ExportJob> JobsOf(ClaimsPrincipal user);

    /// <summary>False when the job has already ended.</summary>
    Task<bool> CancelAsync(Guid jobId, ClaimsPrincipal user, CancellationToken ct = default);

    Task ProcessAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>Null when the user has no such job.</summary>
    Task<ArchiveExportFile?> OpenDownloadAsync(Guid jobId, ClaimsPrincipal user, CancellationToken ct = default);
}

/// <summary>
/// PLAN-81 (P-14, D-81-2): the archive's inventory, made in the background on the model of HR.Contracts' jobs: the list's filters and the
/// requester's recorded scope, a chunk at a time. Every step of a job is one conditional update of its row — by the worker whose lease it is, on
/// a job that still runs — so a cancel stops it at its next chunk, and a worker that lost its lease writes nothing over another's.
/// </summary>
public sealed class ArchiveExportJobService(
    ArchiveDbContext db,
    IPublishEndpoint publish,
    IExportArtifactStore artifacts,
    IHrCoreLookupClient lookup,
    IOptions<ExportJobOptions> options,
    ILogger<ArchiveExportJobService> logger,
    ITenantContext? tenantContext = null) : IArchiveExportJobService
{
    public const string ServiceKey = "records-archive";
    public const string NobodyMessage = "تعذّر تحديد هوية المستخدم.";
    public const string NamesUnavailableMessage = "تعذّرت قراءة أسماء الموظفين من الموارد البشرية، فلم يُنشأ الملف. أعد الطلب بعد قليل.";
    public const string FailedMessage = "تعذّر إنشاء الملف. أعد الطلب، وإن تكرّر ذلك فأبلغ مدير النظام.";
    public const string CancelledMessage = "أُلغي بطلب صاحبه.";
    public const string NotReadyMessage = "الملف غير جاهز.";
    public const string ExpiredMessage = "انتهت صلاحية الملف. اطلب التصدير من جديد.";
    public const string GoneMessage = "الملف لم يعد موجوداً. اطلب التصدير من جديد.";
    public const string ScopeChangedMessage = "تغيّر نطاق صلاحيتك منذ طلب هذا الملف. اطلب التصدير من جديد.";

    public async Task<(Guid? JobId, string? Error)> EnqueueInventoryAsync(ArchiveItemFilter filter, ClaimsPrincipal user, CancellationToken ct = default)
    {
        var snapshot = await SnapshotAsync(user, ct);
        if (snapshot.UserId == Guid.Empty)
            return (null, NobodyMessage);

        var job = new ExportJob
        {
            TenantId = snapshot.TenantId,
            ServiceKey = ServiceKey,
            ExportType = ExportJobTemplates.ArchiveInventoryCsv,
            Status = ExportJobStatus.Pending,
            RequestedByUserId = snapshot.UserId,
            FilterJson = JsonSerializer.Serialize(filter),
            AuthSnapshotJson = ExportJobAuth.Serialize(snapshot),
            TemplateCode = ExportJobTemplates.ArchiveInventoryCsv,
            TemplateVersion = ExportJobTemplates.Version1,
            ExpiresAt = DateTime.UtcNow.AddHours(options.Value.ResultRetentionHours)
        };
        db.ExportJobs.Add(job);
        await publish.Publish<IExportJobRequested>(new
        {
            JobId = job.Id,
            TenantId = job.TenantId,
            ServiceKey,
            job.ExportType
        }, ct);
        await db.SaveChangesAsync(ct);
        return (job.Id, null);
    }

    public IQueryable<ExportJob> JobsOf(ClaimsPrincipal user)
    {
        var id = ExportJobAuth.Capture(user, tenantContext).UserId;
        return db.ExportJobs.AsNoTracking().Where(j => j.RequestedByUserId == id && id != Guid.Empty);
    }

    public async Task<bool> CancelAsync(Guid jobId, ClaimsPrincipal user, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return await JobsOf(user).Where(j => j.Id == jobId && (j.Status == ExportJobStatus.Pending || j.Status == ExportJobStatus.Running))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, ExportJobStatus.Cancelled).SetProperty(j => j.CompletedAt, now).SetProperty(j => j.UpdatedAt, now)
                .SetProperty(j => j.Error, CancelledMessage).SetProperty(j => j.LeaseUntil, (DateTime?)null), ct) == 1;
    }

    public async Task ProcessAsync(Guid jobId, CancellationToken ct = default)
    {
        var owner = Environment.MachineName + ":" + Guid.NewGuid().ToString("N")[..8];
        if (!await ClaimAsync(jobId, owner, ct))
            return;
        // The worker's own rows alone: a job that was cancelled, or that another worker has taken over, is not found.
        var held = db.ExportJobs.Where(j => j.Id == jobId && j.Status == ExportJobStatus.Running && j.LeaseOwner == owner);
        try
        {
            var job = await db.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == jobId, ct);
            await using var temp = new FileStream(
                Path.Combine(Path.GetTempPath(), $"archive-export-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            if (await WriteAsync(job, held, temp, ct) is not { } written)
                return;

            temp.Position = 0;
            var artifact = await artifacts.SaveAsync(job.TenantId, job.Id, written.FileName, written.ContentType, temp, temp.Length, ct);
            var now = DateTime.UtcNow;
            var expires = now.AddHours(options.Value.ResultRetentionHours);
            var completed = await held.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, ExportJobStatus.Completed)
                .SetProperty(j => j.ProcessedCount, written.Rows)
                .SetProperty(j => j.TotalCount, written.Rows)
                .SetProperty(j => j.ResultFileId, artifact.FileId)
                .SetProperty(j => j.ResultBucket, "local")
                .SetProperty(j => j.ResultObjectKey, artifact.RelativePath)
                .SetProperty(j => j.ResultContentType, artifact.ContentType)
                .SetProperty(j => j.ResultFileName, artifact.FileName)
                .SetProperty(j => j.CompletedAt, now)
                .SetProperty(j => j.UpdatedAt, now)
                .SetProperty(j => j.ExpiresAt, expires)
                .SetProperty(j => j.LeaseUntil, (DateTime?)null), ct);
            if (completed == 0)
                await artifacts.DeleteAsync(artifact, CancellationToken.None);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The service stops: the lease is given back, and the message, not acknowledged, starts the job again.
            await held.ExecuteUpdateAsync(s => s.SetProperty(j => j.LeaseUntil, (DateTime?)null), CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Archive export {JobId} failed", jobId);
            var now = DateTime.UtcNow;
            var error = ex is NamesUnavailableException ? NamesUnavailableMessage : FailedMessage;
            await held.ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, ExportJobStatus.Failed).SetProperty(j => j.Error, error)
                .SetProperty(j => j.CompletedAt, now).SetProperty(j => j.UpdatedAt, now).SetProperty(j => j.LeaseUntil, (DateTime?)null), ct);
        }
    }

    public async Task<ArchiveExportFile?> OpenDownloadAsync(Guid jobId, ClaimsPrincipal user, CancellationToken ct = default)
    {
        static ArchiveExportFile Refused(string message, bool isReady = true) => new(null, null, null, message, isReady);

        if (await JobsOf(user).FirstOrDefaultAsync(j => j.Id == jobId, ct) is not { } job
            || ExportJobAuth.Deserialize(job.AuthSnapshotJson) is not { } recorded || !ExportJobAuth.MatchesCurrentUser(recorded, user, tenantContext))
            return null;
        if (job.Status != ExportJobStatus.Completed || string.IsNullOrEmpty(job.ResultObjectKey) || job.ResultFileId is null)
            return Refused(NotReadyMessage, isReady: false);
        if (job.ExpiresAt is { } expires && expires < DateTime.UtcNow)
            return Refused(ExpiredMessage);
        // A file made under a wider or another reach is not handed to one who no longer has it.
        var current = await SnapshotAsync(user, ct);
        if (current.ScopeKind != ExportScopeKinds.Unrestricted && (current.ScopeKind, current.ScopeOrgUnitId) != (recorded.ScopeKind, recorded.ScopeOrgUnitId))
            return Refused(ScopeChangedMessage);
        try
        {
            var stream = await artifacts.OpenReadAsync(
                new ExportArtifactRef(job.ResultFileId.Value, job.ResultObjectKey, job.ResultContentType ?? "application/octet-stream", job.ResultFileName ?? "export.bin"), ct);
            return new ArchiveExportFile(stream, job.ResultFileName, job.ResultContentType, null);
        }
        // The files live in the container: a new one (a deploy) starts without them.
        catch (IOException)
        {
            return Refused(GoneMessage);
        }
    }

    /// <summary>The requester with his scope (PLAN-52, P-7): the job runs without him and applies what is recorded here.</summary>
    private async Task<ExportAuthSnapshot> SnapshotAsync(ClaimsPrincipal user, CancellationToken ct) =>
        ExportJobAuth.WithScope(ExportJobAuth.Capture(user, tenantContext), await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(user, db.OrgUnitSnapshots, ct: ct), user);

    /// <summary>
    /// Takes the job. One that runs under a live lease is waited for: the message came again because its worker died, and then the lease
    /// lapses, or the worker is alive, and then the job ends.
    /// </summary>
    private async Task<bool> ClaimAsync(Guid jobId, string owner, CancellationToken ct)
    {
        while (true)
        {
            var now = DateTime.UtcNow;
            var until = now.AddSeconds(options.Value.LeaseSeconds);
            var taken = await db.ExportJobs
                .Where(j => j.Id == jobId && (j.Status == ExportJobStatus.Pending
                    || (j.Status == ExportJobStatus.Running && (j.LeaseUntil == null || j.LeaseUntil < now))))
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, ExportJobStatus.Running).SetProperty(j => j.StartedAt, j => j.StartedAt ?? now)
                    .SetProperty(j => j.UpdatedAt, now).SetProperty(j => j.LeaseOwner, owner).SetProperty(j => j.LeaseUntil, until), ct);
            if (taken == 1)
                return true;
            if (!await db.ExportJobs.AnyAsync(j => j.Id == jobId && j.Status == ExportJobStatus.Running, ct))
                return false;
            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(options.Value.LeaseSeconds, 1, 5)), ct);
        }
    }

    /// <summary>Writes the rows; null when the job is no longer this worker's (cancelled, or taken over).</summary>
    private async Task<(string FileName, string ContentType, int Rows)?> WriteAsync(ExportJob job, IQueryable<ExportJob> held, Stream output, CancellationToken ct)
    {
        var filter = JsonSerializer.Deserialize<ArchiveItemFilter>(job.FilterJson) ?? throw new InvalidOperationException("The job has no filter.");
        var scope = await ExportJobAuth.RecordedScopeAsync(ExportJobAuth.Deserialize(job.AuthSnapshotJson), db.OrgUnitSnapshots, ct);
        var items = db.ArchiveItems.AsNoTracking().WhereInOrgScope(ArchiveOrgScopeKeys.Registry, scope, db).Matching(filter);
        var total = await items.CountAsync(ct);

        async Task<bool> StillHeldAsync(int done)
        {
            var until = DateTime.UtcNow.AddSeconds(options.Value.LeaseSeconds);
            return await held.ExecuteUpdateAsync(s => s.SetProperty(j => j.ProcessedCount, done).SetProperty(j => j.TotalCount, total)
                .SetProperty(j => j.LeaseUntil, until), ct) == 1;
        }

        if (!await StillHeldAsync(0))
            return null;
        var perFile = Math.Max(1, options.Value.InventoryRowsPerFile);
        var inParts = total > perFile;
        var chunk = Math.Max(50, options.Value.ChunkSize);
        var names = new Dictionary<Guid, HrCoreLookupItem?>();
        var written = 0;
        await using (var file = await ArchiveInventoryWriter.OpenAsync(output, inParts ? perFile : null))
        {
            var rest = items;
            while (true)
            {
                var rows = await rest.NewestFirst().Rows().Take(chunk).ToListAsync(ct);
                await ReadNamesAsync(rows, names, ct);
                foreach (var row in rows)
                {
                    var employee = row.EmployeeId is { } id ? names[id] : null;
                    await file.WriteAsync(ArchiveInventoryCsv.Line(row, employee?.Label, employee?.Sublabel));
                }

                written += rows.Count;
                if (!await StillHeldAsync(written))
                    return null;
                if (rows.Count < chunk)
                    break;
                // The next chunk starts after the last row, not at a number of rows: what is archived meanwhile moves no line.
                var (lastAt, lastId) = (rows[^1].CreatedAt, rows[^1].Id);
                rest = items.Where(i => i.CreatedAt < lastAt || (i.CreatedAt == lastAt && i.Id.CompareTo(lastId) < 0));
            }
        }

        return inParts ? ("archive-inventory.zip", "application/zip", written) : ("archive-inventory.csv", "text/csv; charset=utf-8", written);
    }

    /// <summary>The employees' names and units, fifty at a time (the client's batch); each is asked for once in a job.</summary>
    private async Task ReadNamesAsync(IEnumerable<ArchiveItemRow> rows, Dictionary<Guid, HrCoreLookupItem?> names, CancellationToken ct)
    {
        foreach (var batch in rows.Select(r => r.EmployeeId).OfType<Guid>().Distinct().Where(id => !names.ContainsKey(id)).ToList().Chunk(HrCoreLookupClient.MaxBatchSize))
        {
            IReadOnlyList<HrCoreLookupItem> known;
            try
            {
                known = await lookup.GetEmployeesByIdsAsync(batch, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                throw new NamesUnavailableException(ex);
            }

            foreach (var id in batch)
                names[id] = known.FirstOrDefault(k => k.Id == id);
        }
    }

    private sealed class NamesUnavailableException(Exception inner) : Exception("HR.Core could not be asked for the employees' names.", inner);
}
