using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.CodeGeneration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-76 (P-9): the archive's record of an executed typed disciplinary decision — one <see cref="ArchiveItem"/> per decision, tied to the
/// employee, kept by its source (<c>disciplinary-decision</c>, the decision's id; unique in the agency), classified <c>investigation-case</c>
/// with the retention of the records matrix. Its title is the sanction's name and the effect's day. The appeal's decision on an executed
/// decision adds an index entry with its outcome and day. No free text of the decision is copied — not its notes, the inquiry's conclusion,
/// an appeal's grounds or reasoning — and no raw id is logged.
/// </summary>
public sealed class DisciplinaryArchiveConsumer(
    ArchiveDbContext db,
    ICodeGenerationClient codeClient,
    ILogger<DisciplinaryArchiveConsumer> logger) : IConsumer<IDisciplinaryActionTaken>, IConsumer<IDisciplinaryAppealDecided>
{
    public const string SourceType = "disciplinary-decision";

    /// <summary>The index that keeps one item per source (<c>ArchiveDbContext</c>).</summary>
    public const string OnePerSourceIndex = "IX_ArchiveItems_OnePerSource";

    /// <summary>
    /// A unique violation of <paramref name="index"/> alone (PostgreSQL names it); a store that names none (SQLite, in tests) by the code only.
    /// </summary>
    public static bool IsViolationOf(DbUpdateException exception, string index) =>
        exception.InnerException is Npgsql.PostgresException postgres
            ? postgres.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation && string.Equals(postgres.ConstraintName, index, StringComparison.Ordinal)
            : HRManagement.ServiceDefaults.IntegrationMessageInboxExtensions.IsUniqueViolation(exception);

    public async Task Consume(ConsumeContext<IDisciplinaryActionTaken> context)
    {
        var m = context.Message;
        if (m.Effect is not { } effect || m.EffectFrom is not DateOnly effectFrom)
            return;
        if (await db.ArchiveItems.AnyAsync(i => i.SourceType == SourceType && i.SourceId == m.ActionId, context.CancellationToken))
            return;

        var classification = await DisciplinaryArchiveClassification.EnsureAsync(db, context.CancellationToken);
        var reference = await ArchiveReferenceFactory.CreateReferenceAsync(codeClient, "DISC", nameof(IDisciplinaryActionTaken), context.CancellationToken);
        var title = $"قرار تأديبي — {effect.NameAr} — {effectFrom:yyyy-MM-dd}";
        var item = ArchiveReferenceFactory.CreateItem(title.Length <= 300 ? title : title[..300], reference, "Compliance/Discipline",
            classification.RetentionYears ?? DisciplinaryArchiveClassification.RetentionYears);
        item.ClassificationId = classification.Id;
        item.SourceType = SourceType;
        item.SourceId = m.ActionId;
        item.EmployeeId = m.EmployeeId;
        db.ArchiveItems.Add(item);
        try
        {
            await db.SaveChangesAsync(context.CancellationToken);
        }
        catch (DbUpdateException ex) when (IsViolationOf(ex, OnePerSourceIndex))
        {
            // A second copy at the same moment: the source's index keeps the first item; this delivery is done. Any other refusal (another
            // index, row-level security) is not a duplicate: it propagates.
            db.Entry(item).State = EntityState.Detached;
            return;
        }

        logger.LogInformation("Records.Archive: a disciplinary decision archived Ref={Reference}", reference);
    }

    public async Task Consume(ConsumeContext<IDisciplinaryAppealDecided> context)
    {
        var m = context.Message;
        if (!m.EffectPublished || !m.EffectHadSnapshot)
            return;
        var item = await db.ArchiveItems.FirstOrDefaultAsync(i => i.SourceType == SourceType && i.SourceId == m.ActionId, context.CancellationToken)
            ?? throw new InvalidOperationException("The decision's archive item is not there yet: the effect's message comes first.");

        var summary = $"قرار الاستئناف: {OutcomeAr(m.Outcome)} في {DateOnly.FromDateTime(m.DecidedAt):yyyy-MM-dd}";
        if (await db.ArchiveIndexEntries.AnyAsync(e => e.ArchiveItemId == item.Id && e.Summary == summary, context.CancellationToken))
            return;
        db.ArchiveIndexEntries.Add(new ArchiveIndexEntry { ArchiveItemId = item.Id, Keywords = "استئناف تأديبي", Summary = summary });
        await db.SaveChangesAsync(context.CancellationToken);
    }

    public static string OutcomeAr(string? outcome) => outcome switch
    {
        "Upheld" => "تأييد",
        "Modified" => "تعديل إلى عقوبة أخف",
        "Revoked" => "إلغاء",
        _ => "—"
    };
}

/// <summary>
/// PLAN-76 (P-9): the classification of a disciplinary decision's record — <c>investigation-case</c>, with the retention the records matrix
/// gives it (<c>docs/syr/records-retention-matrix.json</c>; a unit test holds the two equal), ensured once in each agency.
/// </summary>
public static class DisciplinaryArchiveClassification
{
    public const string Code = "investigation-case";
    public const string NameAr = "ملف التحقيق";
    public const int RetentionYears = 20;

    /// <summary>The index that keeps one classification per agency and code (<c>ArchiveDbContext</c>).</summary>
    public const string AgencyCodeIndex = "IX_DocumentClassifications_TenantId_Code";

    public static async Task<DocumentClassification> EnsureAsync(ArchiveDbContext db, CancellationToken ct)
    {
        var existing = await db.DocumentClassifications.FirstOrDefaultAsync(c => c.Code == Code, ct);
        if (existing is not null)
            return existing;

        var created = new DocumentClassification
        {
            Code = Code,
            NameAr = NameAr,
            NameEn = "Investigation / Disciplinary Case",
            RetentionYears = RetentionYears,
            RetentionCode = Code
        };
        db.DocumentClassifications.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
            return created;
        }
        catch (DbUpdateException ex) when (DisciplinaryArchiveConsumer.IsViolationOf(ex, AgencyCodeIndex))
        {
            db.Entry(created).State = EntityState.Detached;
            return await db.DocumentClassifications.FirstAsync(c => c.Code == Code, ct);
        }
    }
}
