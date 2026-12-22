using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Legal;
using HRManagement.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Compliance.Infrastructure.Services;

/// <summary>
/// PLAN-76 (P-6, D-76-1): which sanction a decision may name, frozen when it is submitted. The types are those of the version published for
/// the employee's service regime in his agency; the regime is HR.Core's (his open employment record, through <c>active-regimes</c>), never
/// guessed. A lab version serves only where the seed profile is Demo or Acceptance; a real type with an effect only while its ground stands
/// (a certified source, or an exception still active today).
/// </summary>
public sealed class DisciplinarySanctionResolver(
    ComplianceDbContext db,
    IHrCoreActiveRegimeClient regimes,
    DisciplinaryLegalSourceValidator gate,
    DisciplinaryLabCatalogPolicy lab,
    ILogger<DisciplinarySanctionResolver> logger)
{
    public const string TypeRequiredMessage = "يُحدَّد نوع العقوبة من سلّم العقوبات المنشور قبل تقديم القرار";
    public const string NoRegimeMessage = "لا يوجد نظام خدمة فعّال للموظف";
    public const string RegimeUnreadableMessage = "تعذّر التحقق من نظام خدمة الموظف لدى الموارد البشرية؛ أعد المحاولة";
    public const string NoPublishedMessage = "لا يوجد سلّم عقوبات منشور لنظام خدمة الموظف";
    public const string NotOfPublishedMessage = "نوع العقوبة ليس من سلّم منشور نافذ لنظام خدمة الموظف";

    public sealed record Frozen(SanctionEffectSnapshot? Snapshot, string? Error);

    /// <summary>The employee's regime and the type's place in its published version, then the snapshot; or the refusal by name.</summary>
    public async Task<Frozen> FreezeAsync(Guid employeeId, Guid? sanctionTypeId, DateOnly today, CancellationToken ct = default)
    {
        if (sanctionTypeId is not Guid typeId || typeId == Guid.Empty)
            return new Frozen(null, TypeRequiredMessage);

        string? regime;
        try
        {
            var answer = await regimes.GetActiveRegimesAsync([employeeId], ct);
            regime = answer.FirstOrDefault(r => r.EmployeeId == employeeId)?.LegalRegimeId;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "HR.Core's active regime could not be read for a disciplinary decision.");
            return new Frozen(null, RegimeUnreadableMessage);
        }

        if (string.IsNullOrWhiteSpace(regime))
            return new Frozen(null, NoRegimeMessage);

        var version = await db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types)
            .FirstOrDefaultAsync(v => v.LegalRegimeId == regime && v.State == CatalogVersionState.Published, ct);
        if (version is null)
            return new Frozen(null, NoPublishedMessage);

        var type = version.Types.FirstOrDefault(t => t.Id == typeId);
        if (type is null || !Serves(version, type, today))
            return new Frozen(null, NotOfPublishedMessage);

        return new Frozen(SanctionEffectSnapshot.Of(version, type), null);
    }

    /// <summary>A lab version serves only under the two seed profiles; a real type only while its effect's ground stands.</summary>
    public bool Serves(DisciplinaryCatalogVersion version, DisciplinarySanctionType type, DateOnly today) =>
        version.IsLab ? lab.LabAllowed : gate.EffectStands(type, today);

    /// <summary>The types a decision may name in the current agency, by regime (the form lists them; the submission judges the employee's).</summary>
    public async Task<IReadOnlyList<(DisciplinaryCatalogVersion Version, DisciplinarySanctionType Type)>> PublishedTypesAsync(DateOnly today, CancellationToken ct = default)
    {
        var versions = await db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types)
            .Where(v => v.State == CatalogVersionState.Published)
            .OrderBy(v => v.LegalRegimeId)
            .ToListAsync(ct);
        return versions
            .SelectMany(v => v.Types.OrderBy(t => t.Rank).Where(t => Serves(v, t, today)).Select(t => (v, t)))
            .ToList();
    }

    /// <summary>A substitute for «modified»: a type of the decision's frozen version, with its version (for its snapshot).</summary>
    public async Task<(DisciplinaryCatalogVersion? Version, DisciplinarySanctionType? Type)> TypeOfVersionAsync(Guid versionId, Guid? typeId, CancellationToken ct = default)
    {
        if (typeId is not Guid id)
            return (null, null);
        var version = await db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types).FirstOrDefaultAsync(v => v.Id == versionId, ct);
        return (version, version?.Types.FirstOrDefault(t => t.Id == id));
    }

    public static string Label(DisciplinaryCatalogVersion version, DisciplinarySanctionType type) =>
        $"{ServiceRegimeListRules.NameOf(version.LegalRegimeId)} — {type.NameAr}{(version.IsLab ? " (مختبري — ليست قيماً قانونية)" : "")}";
}
