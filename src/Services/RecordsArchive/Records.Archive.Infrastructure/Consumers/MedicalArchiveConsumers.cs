using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using MassTransit;
using Microsoft.Extensions.Logging;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Consumers;

/// <summary>
/// PLAN-79 (P-7, P-8, D-79-2): the titles of a medical event's archive item — the type or the code, the employee's id and the reference,
/// and no text from the message. TBH079_ScrubClinicalText turns every older title into the same form, so a redelivery still finds it.
/// </summary>
public static class MedicalArchiveTitles
{
    public const string RecommendationPrefix = "ملف طبي — توصية ";
    public const string DecisionPrefix = "ملف طبي — قرار لجنة ";

    public static string Recommendation(string recommendationType, Guid employeeId, Guid recommendationId) =>
        $"{RecommendationPrefix}{recommendationType} للموظف {employeeId} [{recommendationId:N}]";

    public static string Decision(string medicalRef, Guid employeeId, string reference) =>
        $"{DecisionPrefix}{medicalRef} للموظف {employeeId} [{reference}]";
}

public class MedicalRecommendationIssuedArchiveConsumer(
    ArchiveDbContext db,
    ICodeGenerationClient codeClient,
    ILogger<MedicalRecommendationIssuedArchiveConsumer> logger) : IConsumer<IMedicalRecommendationIssued>
{
    public async Task Consume(ConsumeContext<IMedicalRecommendationIssued> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 2, nameof(IMedicalRecommendationIssued));

        // PLAN-79 (P-7, D-79-2): the title is built from the type, the employee's id and the reference — never from the message's text
        // (Details is deprecated, sent empty and read by nobody). It still names one event only, as the check by title needs.
        var title = MedicalArchiveTitles.Recommendation(m.RecommendationType, m.EmployeeId, m.RecommendationId);
        if (await ArchiveReferenceFactory.ExistsByTitleAsync(db, title, context.CancellationToken))
            return;

        var reference = await ArchiveReferenceFactory.CreateReferenceAsync(codeClient, "MEDREC", nameof(IMedicalRecommendationIssued), context.CancellationToken);

        // No employee id next to a medical event in the logs (CodeQL cs/exposure-of-sensitive-information): the archive
        // reference identifies the item.
        logger.LogInformation("Records.Archive: MedicalRecommendationIssued archived Ref={Reference}", reference);

        db.ArchiveItems.Add(ArchiveReferenceFactory.CreateItem(
            title, reference, "HR.Health/Recommendations", retentionYears: 15));
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public class MedicalDecisionIssuedArchiveConsumer(
    ArchiveDbContext db,
    ICodeGenerationClient codeClient,
    ILogger<MedicalDecisionIssuedArchiveConsumer> logger) : IConsumer<IMedicalDecisionIssued>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        var m = context.Message;
        EventSchemaVersion.Require(m.SchemaVersion, supportedMax: 1, nameof(IMedicalDecisionIssued));

        // PLAN-79 (P-7, D-79-2): the code, the employee's id and the reference; Notes is deprecated, sent empty and read by nobody.
        var title = MedicalArchiveTitles.Decision(m.MedicalRef, m.EmployeeId, m.CorrelationId ?? m.MedicalRef);
        if (await ArchiveReferenceFactory.ExistsByTitleAsync(db, title, context.CancellationToken))
            return;

        var reference = await ArchiveReferenceFactory.CreateReferenceAsync(codeClient, "MEDDEC", nameof(IMedicalDecisionIssued), context.CancellationToken);

        logger.LogInformation("Records.Archive: MedicalDecisionIssued archived Ref={Reference}", reference);

        db.ArchiveItems.Add(ArchiveReferenceFactory.CreateItem(
            title, reference, "HR.Health/CommitteeReports", retentionYears: 15));
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
