using HRManagement.ServiceDefaults.CodeGeneration;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>PLAN-81 (P-10): why a form was not saved, and the field it is said beside.</summary>
public sealed record ArchiveFormRefusal(string Field, string Message);

/// <summary>PLAN-81 (P-10): what a person may say of an item; the employee only when it is made.</summary>
public sealed record ArchiveItemDetails(string Title, string? ReferenceNumber, Guid? ClassificationId, string? StorageLocation, ArchiveFormat Format, Guid? EmployeeId = null);

/// <summary>
/// PLAN-81 (P-10, G-ARC-04): an item a person makes or edits. A class for either format, whose retention the item takes; the employee known to
/// HR.Core, with his unit; a reference of the old file's own, unique in the agency, or HR.Core's next number with the prefix GEN.
/// </summary>
public sealed class ArchiveManualItems(ArchiveDbContext db, ICodeGenerationClient codeClient, ArchiveEmployeeUnits employeeUnits)
{
    public const string ClassRequiredMessage = "اختر تصنيفاً من تصنيفات الوثائق.";
    public const string ClassWithoutPlanMessage = "التصنيف المختار بلا مدة احتفاظ: العنصر الرقمي يحتاج تصنيفاً له مدة أو رمز جدول احتفاظ.";
    public const string ReferenceTakenMessage = "هذا المرجع مستعمل في عنصر آخر.";
    public const string ReferenceUnavailableMessage = "تعذّر إصدار رقم مرجعي الآن. اكتب مرجعاً أو أعد المحاولة بعد قليل.";
    public const string EmployeeUnknownMessage = "لا موظف بهذا المعرّف في الموارد البشرية.";
    public const string EmployeeUnavailableMessage = "تعذّر سؤال الموارد البشرية عن الموظف. أعد المحاولة بعد قليل.";

    /// <summary>How many numbers are asked for when a person has typed the ones that come next.</summary>
    private const int NumbersTried = 5;

    public async Task<(ArchiveItem? Item, ArchiveFormRefusal? Refusal)> CreateAsync(ArchiveItemDetails details, Guid? actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(details);
        var (classification, refusal) = await ClassAsync(details, ct);
        if (refusal is not null)
            return (null, refusal);

        ArchiveEmployeeUnit unit = default;
        if (details.EmployeeId is { } employee)
        {
            try
            {
                unit = await employeeUnits.ResolveAsync(employee, ct);
            }
            catch (ArchiveEmployeeUnitUnavailableException)
            {
                return (null, new ArchiveFormRefusal(nameof(details.EmployeeId), EmployeeUnavailableMessage));
            }

            if (!unit.IsKnown)
                return (null, new ArchiveFormRefusal(nameof(details.EmployeeId), EmployeeUnknownMessage));
        }

        // The number last: a refusal above must not spend one.
        var (reference, referenceRefusal) = await ReferenceAsync(details, ct);
        if (referenceRefusal is not null)
            return (null, referenceRefusal);

        var item = new ArchiveItem
        {
            Title = details.Title.Trim(),
            ReferenceNumber = reference!,
            ClassificationId = classification!.Id,
            RetentionPeriodYears = classification.RetentionYears,
            StorageLocation = Clean(details.StorageLocation),
            Format = details.Format,
            EmployeeId = details.EmployeeId,
            OrgUnitId = unit.OrgUnitId
        };
        db.ArchiveItems.Add(item);
        foreach (var step in ArchiveChecklistDefaults.CreateFor(item.Id))
        {
            if (step.Step == ArchiveChecklistStep.Classified)
                ArchiveChecklistDefaults.Mark(step, actor, $"class:{classification.Id}");
            if (step.Step == ArchiveChecklistStep.Ingested)
                ArchiveChecklistDefaults.Mark(step, actor, $"item:{item.Id}");
            db.ArchiveChecklists.Add(step);
        }

        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(item.Id, ArchiveIngestionService.IngestedAction, $"ref:{item.ReferenceNumber}", actor));
        return await SaveAsync(ct) is { } taken ? (null, taken) : (item, null);
    }

    /// <summary>The title, the reference, the class, the place and the format. The retention has its own action and policy; the class's is for new items.</summary>
    public async Task<ArchiveFormRefusal?> EditAsync(ArchiveItem item, ArchiveItemDetails details, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(details);
        var (classification, refusal) = await ClassAsync(details, ct);
        if (refusal is not null)
            return refusal;
        var reference = Clean(details.ReferenceNumber);
        if (reference is null)
            return new ArchiveFormRefusal(nameof(details.ReferenceNumber), "المرجع مطلوب.");
        if (await db.ArchiveItems.AnyAsync(i => i.ReferenceNumber == reference && i.Id != item.Id, ct))
            return new ArchiveFormRefusal(nameof(details.ReferenceNumber), ReferenceTakenMessage);

        item.Title = details.Title.Trim();
        item.ReferenceNumber = reference;
        item.ClassificationId = classification!.Id;
        item.StorageLocation = Clean(details.StorageLocation);
        item.Format = details.Format;
        return await SaveAsync(ct);
    }

    private async Task<(DocumentClassification? Class, ArchiveFormRefusal? Refusal)> ClassAsync(ArchiveItemDetails details, CancellationToken ct)
    {
        var classification = details.ClassificationId is { } id
            ? await db.DocumentClassifications.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
            : null;
        if (classification is null)
            return (null, new ArchiveFormRefusal(nameof(details.ClassificationId), ClassRequiredMessage));
        var probe = new ArchiveItem { Title = details.Title, ReferenceNumber = string.Empty, Format = details.Format, ClassificationId = classification.Id };
        return ArchiveRetentionRules.RequiresClassification(probe) && !ArchiveRetentionRules.HasValidFilePlan(probe, classification)
            ? (null, new ArchiveFormRefusal(nameof(details.ClassificationId), ClassWithoutPlanMessage))
            : (classification, null);
    }

    private async Task<(string? Reference, ArchiveFormRefusal? Refusal)> ReferenceAsync(ArchiveItemDetails details, CancellationToken ct)
    {
        if (Clean(details.ReferenceNumber) is { } typed)
            return await db.ArchiveItems.AnyAsync(i => i.ReferenceNumber == typed, ct)
                ? (null, new ArchiveFormRefusal(nameof(details.ReferenceNumber), ReferenceTakenMessage))
                : (typed, null);

        try
        {
            for (var i = 0; i < NumbersTried; i++)
            {
                var next = await ArchiveReferenceFactory.CreateReferenceAsync(codeClient, ArchiveReferenceFactory.ManualPrefix, "ManualItem", ct);
                if (!await db.ArchiveItems.AnyAsync(a => a.ReferenceNumber == next, ct))
                    return (next, null);
            }
        }
        catch (CodeGenerationUnavailableException)
        {
            // Said beside the field, below.
        }

        return (null, new ArchiveFormRefusal(nameof(details.ReferenceNumber), ReferenceUnavailableMessage));
    }

    /// <summary>Two people with one reference at the same moment: the agency's index decides, and the second is told as if he were later.</summary>
    private async Task<ArchiveFormRefusal?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException ex) when (ArchiveUniqueViolations.IsViolationOf(ex, ArchiveDbContext.OneReferencePerAgencyIndex))
        {
            return new ArchiveFormRefusal(nameof(ArchiveItemDetails.ReferenceNumber), ReferenceTakenMessage);
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
