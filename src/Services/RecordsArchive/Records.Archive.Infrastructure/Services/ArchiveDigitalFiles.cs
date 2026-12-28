using System.Net;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>
/// PLAN-81 (P-10, G-ARC-04): an item's digital files. The size and the SHA-256 are the file store's, read when the archive registers its
/// reference, and the SHA-256 only once the scan is clean: the scan may rewrite the file. A file the scan refused is not linked. Adding,
/// replacing and removing a file each write a custody event and end the item's completeness proof, which a person then gives again.
/// </summary>
public sealed class ArchiveDigitalFiles(
    ArchiveDbContext db, IFileReferenceReader store, IFileReferenceClient references, ILogger<ArchiveDigitalFiles> logger)
{
    public const string LinkedAction = "DigitalFileLinked";
    public const string ReplacedAction = "DigitalFileReplaced";
    public const string RemovedAction = "DigitalFileRemoved";
    public const string AttestedAction = "CompletenessAttested";
    public const string PendingScanEvidence = "pending-scan";

    public const string FileRequiredMessage = "ارفع ملفاً أولاً.";
    public const string RefusedByScanMessage = "رفض الفحص هذا الملف.";
    public const string NotFoundMessage = "الملف غير موجود في مخزن الملفات. ارفعه من جديد.";
    public const string StoreUnavailableMessage = "تعذّر الوصول إلى مخزن الملفات. أعد المحاولة بعد قليل.";
    public const string NothingToAttestMessage = "لا ملفات رقمية لهذا العنصر.";
    public const string NotYetScannedMessage = "لا يُثبت الاكتمال قبل أن يكتمل فحص كل ملفات العنصر.";
    public const string OneRefusedMessage = "رفض الفحص ملفاً من ملفات هذا العنصر: أزله أو استبدله ثم أثبت الاكتمال.";

    public async Task<(DigitalFileRecord? File, ArchiveFormRefusal? Refusal)> AddAsync(Guid archiveItemId, Guid? fileId, Guid? actor, CancellationToken ct)
    {
        var item = await db.ArchiveItems.FirstOrDefaultAsync(i => i.Id == archiveItemId, ct);
        if (item is null)
            return (null, new ArchiveFormRefusal(nameof(DigitalFileRecord.ArchiveItemId), "عنصر الأرشيف مطلوب."));
        var record = new DigitalFileRecord { ArchiveItemId = archiveItemId };
        if (await TakeAsync(record, fileId, ct) is { } refusal)
            return (null, refusal);

        db.DigitalFileRecords.Add(record);
        await SaveChangeAsync(item, record, LinkedAction, Evidence(record), actor, release: record.FileId, ct);
        return (record, null);
    }

    /// <summary>Another file in the same record: the record never moves to another item.</summary>
    public async Task<ArchiveFormRefusal?> ReplaceAsync(DigitalFileRecord record, Guid? fileId, Guid? actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (fileId is not null && fileId == record.FileId)
            return null;
        var item = await db.ArchiveItems.SingleAsync(i => i.Id == record.ArchiveItemId, ct);
        var before = record.FileId;
        if (await TakeAsync(record, fileId, ct) is { } refusal)
            return refusal;

        await SaveChangeAsync(item, record, ReplacedAction, Evidence(record), actor, release: record.FileId, ct);
        await ReleaseAsync(record.Id, before);
        return null;
    }

    public async Task RemoveAsync(DigitalFileRecord record, Guid? actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(record);
        var item = await db.ArchiveItems.SingleAsync(i => i.Id == record.ArchiveItemId, ct);
        db.DigitalFileRecords.Remove(record);
        await SaveChangeAsync(item, record, RemovedAction, Evidence(record), actor, release: null, ct);
        await ReleaseAsync(record.Id, record.FileId);
    }

    /// <summary>
    /// «إثبات اكتمال»: a file whose checksum is still empty is asked for again and takes the store's; what is known by then is kept even when the
    /// proof is refused. The proof is the SHA-256 of the ordered list, every checksum in it.
    /// </summary>
    public async Task<string?> AttestAsync(ArchiveItem item, Guid? actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        var files = await db.DigitalFileRecords.Where(f => f.ArchiveItemId == item.Id).ToListAsync(ct);
        if (files.Count == 0)
            return NothingToAttestMessage;

        string? refusal = null;
        foreach (var file in files.Where(f => string.IsNullOrWhiteSpace(f.Checksum)))
        {
            if (file.FileId is not { } fileId)
            {
                refusal ??= NotYetScannedMessage;
                continue;
            }

            var (answer, unread) = await RegisterAsync(file.Id, fileId, ct);
            if (answer is null)
            {
                refusal ??= unread;
                continue;
            }

            Keep(file, answer);
            if (!answer.IsClean)
                refusal ??= answer.IsRefused ? OneRefusedMessage : NotYetScannedMessage;
        }

        if (refusal is null)
        {
            item.CompletenessAttestation = ArchiveRetentionRules.CompletenessFingerprint(files);
            db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(item.Id, AttestedAction, item.CompletenessAttestation, actor));
        }

        await db.SaveChangesAsync(ct);
        return refusal;
    }

    private async Task<ArchiveFormRefusal?> TakeAsync(DigitalFileRecord record, Guid? fileId, CancellationToken ct)
    {
        if (fileId is not { } id || id == Guid.Empty)
            return new ArchiveFormRefusal(nameof(DigitalFileRecord.FileId), FileRequiredMessage);
        var (answer, unread) = await RegisterAsync(record.Id, id, ct);
        if (answer is null)
            return new ArchiveFormRefusal(nameof(DigitalFileRecord.FileId), unread!);
        if (answer.IsRefused)
        {
            await ReleaseAsync(record.Id, id);
            return new ArchiveFormRefusal(nameof(DigitalFileRecord.FileId), RefusedByScanMessage);
        }

        record.FileId = id;
        Keep(record, answer);
        return null;
    }

    private static void Keep(DigitalFileRecord record, FileReferenceAnswer answer)
    {
        record.FileSizeBytes = answer.Size;
        record.Checksum = answer.IsClean ? answer.Sha256 : null;
    }

    private static string Evidence(DigitalFileRecord record) =>
        string.IsNullOrWhiteSpace(record.Checksum) ? PendingScanEvidence : $"sha256:{record.Checksum}";

    /// <summary>The change, its custody event and the end of the old proof in one save. A save that fails gives back the reference it had taken.</summary>
    private async Task SaveChangeAsync(ArchiveItem item, DigitalFileRecord record, string action, string evidence, Guid? actor, Guid? release, CancellationToken ct)
    {
        item.CompletenessAttestation = null;
        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(item.Id, action, evidence, actor));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch when (release is not null)
        {
            await ReleaseAsync(record.Id, release);
            throw;
        }
    }

    private async Task<(FileReferenceAnswer? Answer, string? Unread)> RegisterAsync(Guid recordId, Guid fileId, CancellationToken ct)
    {
        try
        {
            return (await store.RegisterAndReadAsync(fileId, HolderKey(recordId), ct), null);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return (null, NotFoundMessage);
        }
        // A store that does not answer (a refusal, a time-out, an open circuit) is said on the page; only the caller's own cancellation propagates.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Records.Archive: the file store did not take a reference ({Reason}).", ex.GetType().Name);
            return (null, StoreUnavailableMessage);
        }
    }

    /// <summary>After the save: a reference that could not be given back keeps a file longer than needed, and nothing else.</summary>
    private async Task ReleaseAsync(Guid recordId, Guid? fileId)
    {
        if (fileId is not { } id)
            return;
        try
        {
            await references.ReleaseReferenceAsync(id, HolderKey(recordId));
        }
        catch (Exception ex)
        {
            logger.LogWarning("Records.Archive: the file store did not take back a reference ({Reason}).", ex.GetType().Name);
        }
    }

    private static string HolderKey(Guid recordId) =>
        FileReferenceClientExtensions.BuildHolderKey(HrFileServices.RecordsArchive, nameof(DigitalFileRecord), recordId, nameof(DigitalFileRecord.FileId));
}
