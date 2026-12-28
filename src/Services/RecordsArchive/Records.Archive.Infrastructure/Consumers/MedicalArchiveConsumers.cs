using System.Globalization;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-79 (P-7, P-8): the words a medical event's archive title started with until PLAN-81, whose titles say what and when only. The
/// migrations TBH079_ScrubClinicalText and ARC081_BackfillSource are compiled against the two prefixes: they stay as they are.
/// </summary>
public static class MedicalArchiveTitles
{
    public const string RecommendationPrefix = "ملف طبي — توصية ";
    public const string DecisionPrefix = "ملف طبي — قرار لجنة ";
}

/// <summary>PLAN-81 (P-4): a medical recommendation's archive item, under its own id; neither its type nor any text of it is written.</summary>
public class MedicalRecommendationIssuedArchiveConsumer(ArchiveIngestionService ingestion) : IConsumer<IMedicalRecommendationIssued>
{
    public Task Consume(ConsumeContext<IMedicalRecommendationIssued> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 2, nameof(IMedicalRecommendationIssued));
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.MedicalRecommendation.Code, m.RecommendationId, m.EmployeeId, m.IssuedAt,
                nameof(IMedicalRecommendationIssued)),
            context, context.CancellationToken);
    }
}

/// <summary>
/// PLAN-81 (P-4): a medical committee's decision's archive item, under the decision's id — for a message from before PLAN-78 the report's id in
/// its correlation, which is the same record. Its code is not written.
/// </summary>
public class MedicalDecisionIssuedArchiveConsumer(ArchiveIngestionService ingestion) : IConsumer<IMedicalDecisionIssued>
{
    public Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 1, nameof(IMedicalDecisionIssued));
        var decisionId = m.DecisionId is { } id && id != Guid.Empty
            ? id
            : Guid.TryParse(m.CorrelationId, out var reportId)
                ? reportId
                : throw new InvalidOperationException("رسالة قرار لجنة طبية بلا معرّف قرارها: لا مفتاح لعنصر الأرشيف.");
        return ingestion.ArchiveSourceAsync(
            new ArchiveSourceEvent(ArchiveSourceTypes.MedicalDecision.Code, decisionId, m.EmployeeId, m.EffectiveDate, nameof(IMedicalDecisionIssued)),
            context, context.CancellationToken);
    }
}

/// <summary>
/// PLAN-81 (P-4): a revised committee decision adds an index entry with its day to the original decision's item, as an appeal does to a
/// disciplinary decision's. An original with no item — a code that is never published, or a decision from before the archive kept its id — is
/// left alone.
/// </summary>
public class MedicalDecisionRevisedArchiveConsumer(ArchiveDbContext db) : IConsumer<IMedicalDecisionRevised>
{
    public const string Keyword = "مراجعة قرار لجنة طبية";

    public async Task Consume(ConsumeContext<IMedicalDecisionRevised> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 1, nameof(IMedicalDecisionRevised));
        var itemId = await db.ArchiveItems
            .Where(i => i.SourceType == ArchiveSourceTypes.MedicalDecision.Code && i.SourceId == m.OriginalDecisionId)
            .Select(i => (Guid?)i.Id)
            .FirstOrDefaultAsync(context.CancellationToken);
        if (itemId is not { } archiveItemId)
            return;

        var summary = $"روجع القرار في {m.RevisedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        if (await db.ArchiveIndexEntries.AnyAsync(e => e.ArchiveItemId == archiveItemId && e.Summary == summary, context.CancellationToken))
            return;
        db.ArchiveIndexEntries.Add(new ArchiveIndexEntry { ArchiveItemId = archiveItemId, Keywords = Keyword, Summary = summary });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
