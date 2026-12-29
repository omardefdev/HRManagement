using System.Globalization;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-76 (P-9): the archive's record of an executed typed disciplinary decision — one <see cref="ArchiveItem"/> per decision, tied to the
/// employee, kept by its source (<c>disciplinary-decision</c>, the decision's id; unique in the agency), classified <c>investigation-case</c>
/// with the retention of the records matrix. Its title is the sanction's name and the effect's day. The appeal's decision on an executed
/// decision adds an index entry with its outcome and day. No free text of the decision is copied — not its notes, the inquiry's conclusion,
/// an appeal's grounds or reasoning — and no raw id is logged. Since PLAN-81 the item is made by <see cref="ArchiveIngestionService"/>.
/// </summary>
public sealed class DisciplinaryArchiveConsumer(ArchiveDbContext db, ArchiveIngestionService ingestion)
    : IConsumer<IDisciplinaryActionTaken>, IConsumer<IDisciplinaryAppealDecided>
{
    private const int TitleMaxLength = 300;

    [StagesOutboxMessages]
    public Task Consume(ConsumeContext<IDisciplinaryActionTaken> context)
    {
        var m = context.Message;
        if (m.Effect is not { } effect || m.EffectFrom is not DateOnly effectFrom)
            return Task.CompletedTask;

        var title = $"قرار تأديبي — {effect.NameAr} — {effectFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.DisciplinaryDecision.Code, m.ActionId, m.EmployeeId,
                effectFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), nameof(IDisciplinaryActionTaken),
                Title: title.Length <= TitleMaxLength ? title : title[..TitleMaxLength]),
            context, context.CancellationToken);
    }

    public async Task Consume(ConsumeContext<IDisciplinaryAppealDecided> context)
    {
        var m = context.Message;
        if (!m.EffectPublished || !m.EffectHadSnapshot)
            return;
        var item = await db.ArchiveItems.FirstOrDefaultAsync(
                i => i.SourceType == ArchiveSourceTypes.DisciplinaryDecision.Code && i.SourceId == m.ActionId, context.CancellationToken)
            ?? throw new InvalidOperationException("The decision's archive item is not there yet: the effect's message comes first.");

        var summary = $"قرار الاستئناف: {OutcomeAr(m.Outcome)} في {DateOnly.FromDateTime(m.DecidedAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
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
