using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>PLAN-81 (P-4): the record an event asks the archive to keep.</summary>
/// <param name="SourceType">The kind's code (<see cref="ArchiveSourceTypes"/>); one the archive does not know is refused.</param>
/// <param name="SourceId">The record's id: with the kind, the key one item holds in the agency.</param>
/// <param name="EmployeeId">The employee, or null where the event names none (a complaint).</param>
/// <param name="OccurredAt">The event's time: the date of the title, and what an old separation's item is recognised by.</param>
/// <param name="EventName">The message's name, for the metric of a number that could not be issued.</param>
/// <param name="TransactionId">HR.Contracts' transaction where the event names it; empty for a separation.</param>
/// <param name="Title">A title of its own (a disciplinary decision's); null writes the kind's.</param>
public sealed record ArchiveSourceEvent(
    string SourceType,
    Guid SourceId,
    Guid? EmployeeId,
    DateTime OccurredAt,
    string EventName,
    Guid TransactionId = default,
    string? CorrelationId = null,
    string? Title = null);

/// <summary>
/// PLAN-81 (P-4, G-ARC-01): the one way an event becomes an archive item. In one save: the reference, the class with its retention, the
/// employee and his unit, the title that says what and when, the checklist under the item's id with «مصنّف» and «مُدخَل» done, and the custody
/// event. A source that has its item already makes nothing — the parallel second delivery the index stops included. HR.Contracts waits for
/// the archive's word on the four kinds, so for them <c>ITransactionArchived</c> goes out each time, with the reference the item has: that is
/// how a lost answer is repaired. What cannot be done is thrown, never acknowledged.
/// </summary>
public sealed class ArchiveIngestionService(
    ArchiveDbContext db,
    ICodeGenerationClient codeClient,
    ArchiveEmployeeUnits employeeUnits,
    IOptions<ArchiveSourceClassOptions> classes,
    ILogger<ArchiveIngestionService> logger)
{
    /// <summary>The custody event of an item an event made.</summary>
    public const string IngestedAction = "Ingested";

    public const string SourceSystem = "Records.Archive";

    /// <summary>How far from a separation's completion an item without its source may have been made and still be that separation's.</summary>
    private static readonly TimeSpan AdoptionWindow = TimeSpan.FromDays(1);

    /// <summary>The item of the event's source, made if it is not there; for the four kinds, answered for through <paramref name="publisher"/>.</summary>
    [StagesOutboxMessages]
    public async Task<ArchiveItem> ArchiveSourceAsync(ArchiveSourceEvent source, IPublishEndpoint publisher, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(publisher);
        var type = ArchiveSourceTypes.Find(source.SourceType) ?? throw NoClassFor(source.SourceType);
        if (source.SourceId == Guid.Empty)
            throw new InvalidOperationException($"لا معرّف لمصدر الأرشفة من النوع «{type.NameAr}».");

        var item = await FindAsync(type, source.SourceId, ct)
            ?? await AdoptAsync(type, source, ct)
            ?? await MakeAsync(type, source, ct);

        if (type.AnswersTransaction)
            await StageArchivedAnswerAsync(type, source, item, publisher, ct);
        return item;
    }

    private Task<ArchiveItem?> FindAsync(ArchiveSourceType type, Guid sourceId, CancellationToken ct) =>
        db.ArchiveItems.FirstOrDefaultAsync(i => i.SourceType == type.Code && i.SourceId == sourceId, ct);

    /// <summary>
    /// PLAN-81 (P-7): a separation archived before PLAN-81 is known by its employee alone — its title never held the record's id. Such an item,
    /// made within a day of the completion this message names, is this separation's: it takes the source's id and is answered for. The oldest
    /// first; the update's own condition decides between two deliveries at once, and the second finds what the first took.
    /// </summary>
    private async Task<ArchiveItem?> AdoptAsync(ArchiveSourceType type, ArchiveSourceEvent source, CancellationToken ct)
    {
        if (type != ArchiveSourceTypes.Separation || source.EmployeeId is not { } employee || source.OccurredAt == default)
            return null;

        var (from, to) = (source.OccurredAt - AdoptionWindow, source.OccurredAt + AdoptionWindow);
        var candidates = await db.ArchiveItems
            .Where(i => i.SourceType == type.Code && i.SourceId == null && i.EmployeeId == employee && i.CreatedAt >= from && i.CreatedAt <= to)
            .OrderBy(i => i.CreatedAt).ThenBy(i => i.Id)
            .Select(i => i.Id)
            .ToListAsync(ct);
        foreach (var id in candidates)
        {
            var taken = await db.ArchiveItems.Where(i => i.Id == id && i.SourceId == null)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.SourceId, source.SourceId), ct);
            var item = await FindAsync(type, source.SourceId, ct);
            if (taken == 0 && item is null)
                continue;
            if (taken == 1)
            {
                await CompleteChecklistAsync(source.SourceId, item!, ct);
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Records.Archive: an event took the older item Ref={Reference}", item!.ReferenceNumber);
            }

            return item;
        }

        return null;
    }

    private async Task<ArchiveItem> MakeAsync(ArchiveSourceType type, ArchiveSourceEvent source, CancellationToken ct)
    {
        // The class and the unit first: a refusal or an HR.Core that does not answer must not spend a number.
        var recordClass = ArchiveRecordClasses.Find(classes.Value.SourceClasses.GetValueOrDefault(type.Code)) ?? throw NoClassFor(type.Code);
        var classification = await ArchiveRecordClasses.EnsureAsync(db, recordClass, ct);
        var unit = source.EmployeeId is { } employee ? await employeeUnits.ResolveAsync(employee, ct) : default;
        var reference = await ArchiveReferenceFactory.CreateReferenceAsync(codeClient, type.ReferencePrefix, source.EventName, ct);

        var item = new ArchiveItem
        {
            Title = source.Title ?? type.TitleOn(source.OccurredAt),
            ReferenceNumber = reference,
            Format = ArchiveFormat.Digital,
            StorageLocation = type.StorageLocation,
            ClassificationId = classification.Id,
            RetentionPeriodYears = classification.RetentionYears ?? recordClass.RetentionYears,
            SourceType = type.Code,
            SourceId = source.SourceId,
            EmployeeId = source.EmployeeId,
            OrgUnitId = unit.OrgUnitId
        };
        var custody = ArchiveEvidenceRules.CreateCustody(item.Id, IngestedAction, reference, actor: null);
        db.ArchiveItems.Add(item);
        db.CustodyEvents.Add(custody);
        var checklist = await CompleteChecklistAsync(source.SourceId, item, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ArchiveUniqueViolations.IsViolationOf(ex, ArchiveDbContext.OnePerSourceIndex))
        {
            // A second copy at the same moment: the source's index kept the first item, and this delivery answers with that one's reference.
            // Any other refusal (another index, row-level security) is not a duplicate: it propagates.
            foreach (var step in checklist)
                db.Entry(step).State = EntityState.Detached;
            foreach (var snapshot in db.ChangeTracker.Entries<HRManagement.SharedKernel.Entities.EmployeeOrgUnitSnapshot>()
                         .Where(e => e.State == EntityState.Added).ToList())
                snapshot.State = EntityState.Detached;
            db.Entry(custody).State = EntityState.Detached;
            db.Entry(item).State = EntityState.Detached;
            var kept = await FindAsync(type, source.SourceId, ct);
            if (kept is null)
                throw;
            return kept;
        }

        // The reference, and nothing else of the item: an employee's id beside a medical kind is private data (cs/exposure-of-sensitive-information).
        logger.LogInformation("Records.Archive: an event archived Ref={Reference}", reference);
        return item;
    }

    /// <summary>
    /// The item's checklist: the rows its saga's party staged under the source's id become the item's, or new ones are made; «مصنّف» and
    /// «مُدخَل» are done, with the reference as their evidence.
    /// </summary>
    private async Task<IReadOnlyList<ArchiveChecklist>> CompleteChecklistAsync(Guid sourceId, ArchiveItem item, CancellationToken ct)
    {
        var steps = await db.ArchiveChecklists.Where(c => c.CorrelationId == sourceId).ToListAsync(ct);
        foreach (var staged in steps)
            staged.CorrelationId = item.Id;
        foreach (var missing in ArchiveChecklistDefaults.CreateFor(item.Id).Where(d => steps.All(s => s.Step != d.Step)).ToList())
        {
            db.ArchiveChecklists.Add(missing);
            steps.Add(missing);
        }

        foreach (var done in steps.Where(s => s.Step is ArchiveChecklistStep.Classified or ArchiveChecklistStep.Ingested))
            ArchiveChecklistDefaults.Mark(done, done.CompletedBy, item.ReferenceNumber);
        return steps;
    }

    /// <summary>The caller is a consumer: its outbox keeps the answer and the item in one transaction (ConsumerOutbox).</summary>
    [StagesOutboxMessages]
    private static Task StageArchivedAnswerAsync(ArchiveSourceType type, ArchiveSourceEvent source, ArchiveItem item, IPublishEndpoint publisher, CancellationToken ct) =>
        publisher.Publish<ITransactionArchived>(new
        {
            source.TransactionId,
            EmployeeId = source.EmployeeId ?? item.EmployeeId ?? Guid.Empty,
            ArchiveRef = item.ReferenceNumber,
            ArchivedAt = item.CreatedAt,
            SourceSystem,
            source.CorrelationId,
            SourceType = type.Code,
            SourceId = (Guid?)source.SourceId
        }, ct);

    /// <summary>PLAN-81 (P-5): an <see cref="InvalidOperationException"/> goes to <c>_error</c> with its reason and is not retried.</summary>
    private static InvalidOperationException NoClassFor(string? sourceType) =>
        new($"لا فئة أرشيف مربوطة بنوع المصدر «{sourceType}»");
}
