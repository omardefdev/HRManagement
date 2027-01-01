using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Legal;
using HRManagement.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Compliance.Infrastructure.Services;

/// <summary>PLAN-76 (P-6): whether a lab version may serve a new decision: only where the seed profile is <c>Demo</c> or <c>Acceptance</c>.</summary>
public sealed record DisciplinaryLabCatalogPolicy(bool LabAllowed);

/// <summary>What a type's form carries (the server derives nothing else from it).</summary>
public sealed record SanctionTypeRequest(
    string? Code,
    int Rank,
    string? NameAr,
    SanctionCategory Category,
    string? LegalSourceId,
    string? Article,
    string? Str002ExceptionId,
    decimal? DeductionPercent,
    int? DeductionMonths,
    int? SuspensionDays,
    decimal? SuspensionPayPercent,
    int? PromotionBlockMonths,
    int? RaiseBlockMonths,
    int? ErasureMonths);

public sealed record CatalogResult(bool Success, string? Error = null, Guid? Id = null)
{
    public static CatalogResult Ok(Guid? id = null) => new(true, null, id);

    public static CatalogResult Refused(string error) => new(false, error);
}

/// <summary>
/// PLAN-76 (P-4, P-5, G-ER-04): the governed catalogue of sanctions. A draft is created for a regime of the pack and edited (its cap, its
/// types); its review, certification and publication are three different people (<see cref="SanctionCatalogRules"/>), and publishing runs
/// the certification gate (<see cref="DisciplinaryLegalSourceValidator"/>) and supersedes the regime's published version in the same save.
/// Every call runs in the current agency.
/// </summary>
public sealed class DisciplinaryCatalogService(
    ComplianceDbContext db,
    DisciplinaryLegalSourceValidator gate,
    TimeProvider clock,
    ILogger<DisciplinaryCatalogService> logger)
{
    public const string ChangedMessage = "تغيّر السلّم أثناء الحفظ: أعد فتح الصفحة وحاول مجدداً.";
    public const string NotFoundMessage = "السلّم غير موجود.";
    public const string EditorsFullMessage = "حرّر هذا السلّم عشرة أشخاص: تُنشأ مسودة جديدة";

    public DateOnly Today() => DisciplinaryDecisionService.DayOf(clock.GetUtcNow().UtcDateTime);

    public Task<DisciplinaryCatalogVersion?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Set<DisciplinaryCatalogVersion>().Include(v => v.Types).FirstOrDefaultAsync(v => v.Id == id, ct);

    /// <summary>The published version of a regime in the current agency (none: null).</summary>
    public Task<DisciplinaryCatalogVersion?> PublishedAsync(string regimeId, CancellationToken ct = default) =>
        db.Set<DisciplinaryCatalogVersion>().AsNoTracking().Include(v => v.Types)
            .FirstOrDefaultAsync(v => v.LegalRegimeId == regimeId && v.State == CatalogVersionState.Published, ct);

    public async Task<CatalogResult> CreateDraftAsync(string? regimeId, decimal cap, Guid? actor, CancellationToken ct = default)
    {
        if (!ServiceRegimeListRules.IsKnown(regimeId))
            return CatalogResult.Refused(SanctionCatalogRules.UnknownRegimeMessage);
        if (SanctionCatalogRules.CheckCap(cap) is { } capError)
            return CatalogResult.Refused(capError);
        if (actor is not Guid editor || editor == Guid.Empty)
            return CatalogResult.Refused(SanctionCatalogRules.EditorReviewsMessage);

        var regime = regimeId!.Trim();
        var number = await db.Set<DisciplinaryCatalogVersion>().Where(v => v.LegalRegimeId == regime).Select(v => (int?)v.Number).MaxAsync(ct) ?? 0;
        var version = new DisciplinaryCatalogVersion
        {
            LegalRegimeId = regime,
            Number = number + 1,
            MonthlyDeductionCapPercent = cap,
            State = CatalogVersionState.Draft,
            Editors = SanctionCatalogRules.AddEditor(null, editor)
        };
        db.Set<DisciplinaryCatalogVersion>().Add(version);
        return await SaveAsync(version.Id, ct);
    }

    public async Task<CatalogResult> UpdateCapAsync(Guid versionId, decimal cap, Guid? actor, CancellationToken ct = default)
    {
        var version = await FindAsync(versionId, ct);
        if (version is null)
            return CatalogResult.Refused(NotFoundMessage);
        if (SanctionCatalogRules.CheckCap(cap) is { } capError)
            return CatalogResult.Refused(capError);
        if (Edit(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        // A lower cap is not below any type's deduction.
        if (version.Types.Where(t => t.DeductionPercent > cap).Select(t => t.NameAr).FirstOrDefault() is { } over)
            return CatalogResult.Refused($"{SanctionCatalogRules.DeductionCapMessage}: «{over}»");
        version.MonthlyDeductionCapPercent = cap;
        return await SaveAsync(version.Id, ct);
    }

    public async Task<CatalogResult> AddTypeAsync(Guid versionId, SanctionTypeRequest request, Guid? actor, CancellationToken ct = default)
    {
        var version = await FindAsync(versionId, ct);
        if (version is null)
            return CatalogResult.Refused(NotFoundMessage);
        var type = new DisciplinarySanctionType { CatalogVersionId = version.Id, TenantId = version.TenantId };
        Fill(type, request);
        if ((SanctionCatalogRules.CheckType(type, version.MonthlyDeductionCapPercent) ?? SanctionCatalogRules.CheckUnique(version.Types, type)
             ?? gate.CheckForEntry(type.LegalSourceId, type.Str002ExceptionId, Today())) is { } invalid)
            return CatalogResult.Refused(invalid);
        if (Edit(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        db.Set<DisciplinarySanctionType>().Add(type);
        return await SaveAsync(type.Id, ct);
    }

    public async Task<CatalogResult> EditTypeAsync(Guid typeId, SanctionTypeRequest request, Guid? actor, CancellationToken ct = default)
    {
        var type = await db.Set<DisciplinarySanctionType>().FirstOrDefaultAsync(t => t.Id == typeId, ct);
        var version = type is null ? null : await FindAsync(type.CatalogVersionId, ct);
        if (type is null || version is null)
            return CatalogResult.Refused(NotFoundMessage);
        var probe = new DisciplinarySanctionType { Id = type.Id, CatalogVersionId = version.Id };
        Fill(probe, request);
        if ((SanctionCatalogRules.CheckType(probe, version.MonthlyDeductionCapPercent) ?? SanctionCatalogRules.CheckUnique(version.Types, probe)
             ?? gate.CheckForEntry(probe.LegalSourceId, probe.Str002ExceptionId, Today())) is { } invalid)
            return CatalogResult.Refused(invalid);
        if (Edit(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        Fill(type, request);
        return await SaveAsync(type.Id, ct);
    }

    public async Task<CatalogResult> RemoveTypeAsync(Guid typeId, Guid? actor, CancellationToken ct = default)
    {
        var type = await db.Set<DisciplinarySanctionType>().FirstOrDefaultAsync(t => t.Id == typeId, ct);
        var version = type is null ? null : await FindAsync(type.CatalogVersionId, ct);
        if (type is null || version is null)
            return CatalogResult.Refused(NotFoundMessage);
        if (Edit(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        db.Set<DisciplinarySanctionType>().Remove(type);
        return await SaveAsync(version.Id, ct);
    }

    public async Task<CatalogResult> ReviewAsync(Guid versionId, Guid? actor, CancellationToken ct = default)
    {
        var version = await FindAsync(versionId, ct);
        if (version is null)
            return CatalogResult.Refused(NotFoundMessage);
        if (SanctionCatalogRules.CheckReview(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        version.State = CatalogVersionState.Reviewed;
        version.ReviewedBy = actor;
        version.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        return await SaveAsync(version.Id, ct);
    }

    public async Task<CatalogResult> CertifyAsync(Guid versionId, Guid? actor, CancellationToken ct = default)
    {
        var version = await FindAsync(versionId, ct);
        if (version is null)
            return CatalogResult.Refused(NotFoundMessage);
        if (SanctionCatalogRules.CheckCertify(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        version.State = CatalogVersionState.Certified;
        version.CertifiedBy = actor;
        version.CertifiedAt = clock.GetUtcNow().UtcDateTime;
        return await SaveAsync(version.Id, ct);
    }

    /// <summary>The gate, then the publication: the regime's published version is superseded in the same save (one published per regime).</summary>
    public async Task<CatalogResult> PublishAsync(Guid versionId, Guid? actor, CancellationToken ct = default)
    {
        var version = await FindAsync(versionId, ct);
        if (version is null)
            return CatalogResult.Refused(NotFoundMessage);
        if (SanctionCatalogRules.CheckPublish(version, actor) is { } refusal)
            return CatalogResult.Refused(refusal);
        var today = Today();
        foreach (var type in version.Types.OrderBy(t => t.Rank))
        {
            if (gate.CheckForPublish(type, today) is { } blocked)
                return CatalogResult.Refused(blocked);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var previous = await db.Set<DisciplinaryCatalogVersion>()
            .Where(v => v.LegalRegimeId == version.LegalRegimeId && v.State == CatalogVersionState.Published && v.Id != version.Id)
            .ToListAsync(ct);
        foreach (var old in previous)
        {
            old.State = CatalogVersionState.Superseded;
            old.SupersededAt = now;
        }

        // The unique index allows one published version per agency and regime: the old one leaves the set first, in the same transaction.
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            if (previous.Count > 0)
                await db.SaveChangesAsync(ct);
            version.State = CatalogVersionState.Published;
            version.PublishedBy = actor;
            version.PublishedAt = now;
            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return CatalogResult.Refused(ChangedMessage);
        }

        logger.LogInformation("Disciplinary catalogue {VersionId} ({Regime} no. {Number}) published; {Superseded} superseded.",
            version.Id, version.LegalRegimeId, version.Number, previous.Count);
        return CatalogResult.Ok(version.Id);
    }

    private static string? Edit(DisciplinaryCatalogVersion version, Guid? actor)
    {
        if (actor is not Guid editor || editor == Guid.Empty)
            return SanctionCatalogRules.EditorReviewsMessage;
        if (SanctionCatalogRules.EditorsFull(version, editor))
            return EditorsFullMessage;
        return SanctionCatalogRules.ApplyEdit(version, editor);
    }

    private static void Fill(DisciplinarySanctionType type, SanctionTypeRequest request)
    {
        type.Code = (request.Code ?? string.Empty).Trim();
        type.Rank = request.Rank;
        type.NameAr = (request.NameAr ?? string.Empty).Trim();
        type.Category = request.Category;
        type.LegalSourceId = (request.LegalSourceId ?? string.Empty).Trim();
        type.Article = (request.Article ?? string.Empty).Trim();
        type.Str002ExceptionId = string.IsNullOrWhiteSpace(request.Str002ExceptionId) ? null : request.Str002ExceptionId.Trim();
        type.DeductionPercent = request.DeductionPercent;
        type.DeductionMonths = request.DeductionMonths;
        type.SuspensionDays = request.SuspensionDays;
        type.SuspensionPayPercent = request.SuspensionPayPercent;
        type.PromotionBlockMonths = request.PromotionBlockMonths;
        type.RaiseBlockMonths = request.RaiseBlockMonths;
        type.ErasureMonths = request.ErasureMonths;
    }

    private async Task<CatalogResult> SaveAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return CatalogResult.Ok(id);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return CatalogResult.Refused(ChangedMessage);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };
}
