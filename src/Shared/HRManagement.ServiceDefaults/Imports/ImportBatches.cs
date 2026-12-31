using System.Security.Cryptography;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults.Imports;

/// <summary>What is kept of an uploaded file.</summary>
public sealed record ImportFile(string Name, long Size, string Sha256)
{
    public static ImportFile Of(string? name, byte[] content) =>
        new(SafeName(name), content.LongLength, Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant());

    /// <summary>The name without a path and without control characters, cut to its column.</summary>
    private static string SafeName(string? name)
    {
        var last = (name ?? string.Empty).Replace('\\', '/').Split('/')[^1];
        var clean = string.Concat(last.Where(c => !char.IsControl(c))).Trim();
        return clean.Length switch { 0 => "ملف.xlsx", > 200 => clean[..200], _ => clean };
    }
}

/// <summary>A batch that was uploaded, or the sentence that refuses it. <see cref="CancelledNumber"/>: the unapplied batch it replaced.</summary>
public sealed record ImportUpload(ImportBatch? Batch, string? Refusal, int? CancelledNumber = null);

/// <summary>
/// PLAN-82 (P-5): the life of a batch, the same for every service that takes files: one open batch of a kind, two people, one message for
/// each step, a cancel that holds from the next step, and rows whose content goes when the batch ends. What a step does is its service's.
/// Every act first holds the batch's row, so two of them follow one another.
/// </summary>
public sealed class ImportBatches(DbContext db, IPublishEndpoint publish, string serviceKey)
{
    /// <summary>A batch nobody applied ends by itself after this many days, when somebody next opens the page or uploads a file.</summary>
    public const int UnappliedDays = 14;

    public const string NobodyMessage = "تعذّرت معرفة المستخدم؛ سجّل الدخول من جديد.";
    public const string OwnFileMessage = "من رفع الملف لا يطبّقه: يطبّقه شخص ثانٍ.";
    public const string NotReadyMessage = "الدفعة ليست جاهزة للتطبيق.";
    public const string EndedMessage = "انتهت هذه الدفعة من قبل.";
    public const string UploadedMeanwhileMessage = "رُفع ملف آخر في اللحظة نفسها. افتح القائمة وانظر الدفعة الأخيرة.";
    public const string NobodyAppliedMessage = "أُلغيت تلقائياً: لم يطبّقها أحد خلال 14 يوماً.";

    public DbSet<ImportBatch> Batches => db.Set<ImportBatch>();

    public DbSet<ImportRow> Rows => db.Set<ImportRow>();

    /// <summary>
    /// The rows of a file in one statement: thousands of them go in while a request waits, and what the audit keeps of an upload is its batch.
    /// The table's row security judges them like any other write.
    /// </summary>
    private Task<int> WriteRowsAsync(ImportBatch batch, IReadOnlyList<ImportRow> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray();
        var parts = rows.Select(r => (int)r.Part).ToArray();
        var numbers = rows.Select(r => r.Number).ToArray();
        var keys = rows.Select(r => r.Key).ToArray();
        var shown = rows.Select(r => r.KeyShown).ToArray();
        var units = rows.Select(r => r.UnitCode).ToArray();
        var contents = rows.Select(r => r.Content).ToArray();
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ImportRows" ("Id", "TenantId", "BatchId", "Part", "Number", "Key", "KeyShown", "UnitCode", "Content", "Result", "CreatedAt", "UpdatedAt")
            SELECT r.id, {batch.TenantId}, {batch.Id}, r.part, r.number, r.key, r.shown, r.unit, r.content, {(int)ImportRowResult.Unchecked}, {batch.CreatedAt}, {batch.CreatedAt}
            FROM unnest({ids}, {parts}, {numbers}, {keys}, {shown}, {units}, {contents}) AS r (id, part, number, key, shown, unit, content)
            """, ct);
    }

    /// <summary>
    /// Stores a file's rows as a new batch and asks for its check. The unapplied batch of the same kind is cancelled; while one is being
    /// applied the upload is refused.
    /// </summary>
    public async Task<ImportUpload> UploadAsync(
        ImportBatchKind kind, ImportFile file, IReadOnlyList<string> fileNotes, string? reference, ImportActor? uploader,
        IReadOnlyList<ImportRow> rows, CancellationToken ct)
    {
        if (uploader is not { } by)
            return new ImportUpload(null, NobodyMessage);
        try
        {
            return await OutboxUnitOfWork.ExecuteAsync(db, async token =>
            {
                int? cancelled = null;
                var openId = await Batches.Where(b => b.Kind == kind
                        && (b.Status == ImportBatchStatus.Checking || b.Status == ImportBatchStatus.Ready || b.Status == ImportBatchStatus.Applying))
                    .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(token);
                if (openId is { } id && await HoldAsync(id, token) is { IsOpen: true } open)
                {
                    if (open.Status == ImportBatchStatus.Applying)
                        return new ImportUpload(null, $"تُطبَّق الآن الدفعة رقم {open.Number}. انتظر انتهاءها أو ألغها، ثم ارفع الملف.");
                    await EndAsync(open, ImportBatchStatus.Cancelled, by.Id, token);
                    // The index allows one open batch: the old one is closed before the new one is written.
                    await db.SaveChangesAsync(token);
                    cancelled = open.Number;
                }

                var now = DateTime.UtcNow;
                var notes = string.Join('\n', fileNotes);
                var batch = new ImportBatch
                {
                    Kind = kind,
                    Number = (await Batches.Where(b => b.Kind == kind).MaxAsync(b => (int?)b.Number, token) ?? 0) + 1,
                    FileName = file.Name,
                    FileSize = file.Size,
                    FileSha256 = file.Sha256,
                    FileNotes = notes.Length switch { 0 => null, > 2000 => notes[..2000], _ => notes },
                    Reference = reference,
                    UploadedBy = by.Id,
                    UploadedByName = by.Name,
                    LastMovedAt = now
                };
                Batches.Add(batch);
                await RequestStepAsync(batch.Id, token);
                await db.SaveChangesAsync(token);
                await WriteRowsAsync(batch, rows, token);
                return new ImportUpload(batch, null, cancelled);
            }, ct);
        }
        catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return new ImportUpload(null, UploadedMeanwhileMessage);
        }
    }

    /// <summary>
    /// The second person's word: the application starts. The sentence that refuses it, or null. <paramref name="uploaderMay"/> is for a bank's
    /// file alone, whose rows each have their own first person.
    /// </summary>
    public async Task<string?> StartApplyingAsync(Guid batchId, ImportActor? applier, CancellationToken ct, bool uploaderMay = false)
    {
        if (applier is not { } by)
            return NobodyMessage;
        return await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            if (await HoldAsync(batchId, token) is not { Status: ImportBatchStatus.Ready } batch)
                return NotReadyMessage;
            if (!uploaderMay && batch.UploadedBy == by.Id)
                return OwnFileMessage;
            batch.Status = ImportBatchStatus.Applying;
            batch.AppliedBy = by.Id;
            batch.AppliedByName = by.Name;
            batch.ApplyStartedAt = batch.LastMovedAt = DateTime.UtcNow;
            await RequestStepAsync(batch.Id, token);
            await db.SaveChangesAsync(token);
            return null;
        }, ct);
    }

    /// <summary>Ends an open batch; what its application had already made stays. Waits for the step at work, and holds from the next one.</summary>
    public async Task<string?> CancelAsync(Guid batchId, Guid? user, CancellationToken ct)
    {
        if (user is not { } by)
            return NobodyMessage;
        return await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            if (await HoldAsync(batchId, token) is not { IsOpen: true } batch)
                return EndedMessage;
            await EndAsync(batch, ImportBatchStatus.Cancelled, by, token);
            await db.SaveChangesAsync(token);
            return null;
        }, ct);
    }

    /// <summary>«متابعة»: asks again for the step of a batch that stands still. «إعادة الفحص» (<paramref name="recheck"/>) returns a checked one to its check.</summary>
    public async Task<string?> ContinueAsync(Guid batchId, bool recheck, CancellationToken ct) =>
        await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            var batch = await HoldAsync(batchId, token);
            if (recheck && batch is { Status: ImportBatchStatus.Ready })
                batch.Status = ImportBatchStatus.Checking;
            if (batch is not { Status: ImportBatchStatus.Checking or ImportBatchStatus.Applying })
                return EndedMessage;
            batch.Halt = null;
            await RequestStepAsync(batch.Id, token);
            await db.SaveChangesAsync(token);
            return null;
        }, ct);

    /// <summary>Cancels the batches of a kind nobody applied in <see cref="UnappliedDays"/> days, so no content stays behind.</summary>
    public async Task EndForgottenAsync(ImportBatchKind kind, CancellationToken ct)
    {
        var limit = DateTime.UtcNow.AddDays(-UnappliedDays);
        var forgotten = await Batches.Where(b => b.Kind == kind && b.CreatedAt < limit
            && (b.Status == ImportBatchStatus.Checking || b.Status == ImportBatchStatus.Ready)).Select(b => b.Id).ToListAsync(ct);
        foreach (var id in forgotten)
        {
            await OutboxUnitOfWork.ExecuteAsync(db, async token =>
            {
                if (await HoldAsync(id, token) is not { Status: ImportBatchStatus.Checking or ImportBatchStatus.Ready } batch)
                    return;
                await EndAsync(batch, ImportBatchStatus.Cancelled, null, token);
                batch.Halt = NobodyAppliedMessage;
            }, ct);
        }
    }

    /// <summary>
    /// One step of a batch, as its state asks: the check of all its rows, or the next part of its application (<paramref name="apply"/>, false
    /// when nothing was left). Nothing for a batch that ended, waits for a person, or is held by a sentence.
    /// </summary>
    public async Task RunStepAsync(
        Guid batchId, Func<ImportBatch, CancellationToken, Task> check, Func<ImportBatch, CancellationToken, Task<bool>> apply, CancellationToken ct)
    {
        await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            if (await HoldAsync(batchId, token) is not { IsMoving: true } batch)
                return;
            using var actingFor = ActingUserScope.Begin(batch.AppliedBy ?? batch.UploadedBy);
            if (batch.Status == ImportBatchStatus.Checking)
            {
                await check(batch, token);
            }
            else if (await apply(batch, token))
            {
                batch.LastMovedAt = DateTime.UtcNow;
                await RequestStepAsync(batch.Id, token);
            }
            else
            {
                await EndAsync(batch, ImportBatchStatus.Applied, cancelledBy: null, token);
            }
        }, ct);

        // The events of the step are sent after it, one by one, each followed by a save on this same context: with the step's thousands of
        // entities still tracked, every one of those saves looks through them all (half a second an event).
        db.ChangeTracker.Clear();
    }

    /// <summary>The batch with its row held until the transaction ends, read after the lock was given.</summary>
    public async Task<ImportBatch?> HoldAsync(Guid batchId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "ImportBatches" WHERE "Id" = {batchId} FOR UPDATE""", ct);
        var batch = await Batches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is not null)
            await db.Entry(batch).ReloadAsync(ct);
        return batch;
    }

    /// <summary>Closes the batch and empties its rows' content. The caller saves.</summary>
    public async Task EndAsync(ImportBatch batch, ImportBatchStatus status, Guid? cancelledBy, CancellationToken ct)
    {
        batch.Status = status;
        batch.CancelledBy = cancelledBy;
        batch.Halt = null;
        batch.EndedAt = batch.LastMovedAt = DateTime.UtcNow;
        await Rows.Where(r => r.BatchId == batch.Id && r.Content != null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Content, (string?)null), ct);
    }

    /// <summary>Stages the message of the next step; the caller's save writes it with what this step did.</summary>
    [StagesOutboxMessages]
    public Task RequestStepAsync(Guid batchId, CancellationToken ct) =>
        publish.Publish<IImportStepRequested>(new { ServiceKey = serviceKey, BatchId = batchId }, ct);

    /// <summary>A page of batches with the numbers of each.</summary>
    public async Task<PaginatedList<ImportBatchLine>> ListAsync(ImportBatchKind[] kinds, ImportBatchFilter filter, CancellationToken ct)
    {
        var page = await Batches.AsNoTracking().Where(b => kinds.Contains(b.Kind)).Matching(filter)
            .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id)
            .ToPaginatedListAsync(filter.Page, SearchFilterBase.DefaultPageSize, ct);
        var counts = (await CountAsync([.. page.Items.Select(b => b.Id)], ct)).ToLookup(c => c.BatchId);
        return new PaginatedList<ImportBatchLine>(
            [.. page.Items.Select(b => new ImportBatchLine(b, ImportPartTotals.From(counts[b.Id])))], page.TotalCount, page.PageIndex, page.PageSize);
    }

    public async Task<IReadOnlyList<ImportPartTotals>> TotalsAsync(Guid batchId, CancellationToken ct) =>
        ImportPartTotals.From(await CountAsync([batchId], ct));

    public Task<PaginatedList<ImportRow>> RowsAsync(Guid batchId, ImportRowFilter filter, CancellationToken ct) =>
        Rows.AsNoTracking().Where(r => r.BatchId == batchId).Matching(filter).OrderBy(r => r.Part).ThenBy(r => r.Number).ThenBy(r => r.Id)
            .ToPaginatedListAsync(filter.Page, SearchFilterBase.DefaultPageSize, ct);

    private Task<List<ImportCount>> CountAsync(Guid[] batchIds, CancellationToken ct) =>
        Rows.AsNoTracking().Where(r => batchIds.Contains(r.BatchId))
            .GroupBy(r => new { r.BatchId, r.Part, r.Result })
            .Select(g => new ImportCount(g.Key.BatchId, g.Key.Part, g.Key.Result, g.Count()))
            .ToListAsync(ct);
}
