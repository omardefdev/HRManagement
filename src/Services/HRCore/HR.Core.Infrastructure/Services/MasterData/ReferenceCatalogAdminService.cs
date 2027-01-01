using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Localization;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Seeding;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.MasterData;

public sealed record ReferenceCatalogListItem(
    ReferenceCatalogEntry Entry,
    bool IsPlatformOwned,
    bool CanMutate);

public interface IReferenceCatalogAdminService
{
    Task<IReadOnlyList<ReferenceCatalogListItem>> ListAsync(
        CatalogKind kind,
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<ReferenceCatalogEntry?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<(ReferenceCatalogEntry? Entry, string? Error)> CreateAsync(
        CatalogKind kind,
        string code,
        string nameAr,
        string? nameEn,
        DateTime? validFrom,
        DateTime? validTo,
        CancellationToken ct = default);

    Task<(ReferenceCatalogEntry? Entry, string? Error)> UpdateAsync(
        Guid id,
        string nameAr,
        string? nameEn,
        DateTime? validFrom,
        DateTime? validTo,
        CancellationToken ct = default);

    Task<(bool Success, string? Error)> DeactivateAsync(
        Guid id,
        string? replacedByCode,
        CancellationToken ct = default);

    Task<(bool Success, string? Error)> ReactivateAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ReferenceImpactAnalyzer.ImpactResult>> AnalyzeImpactAsync(
        Guid id,
        CancellationToken ct = default);

    bool IsPlatformOwned(ReferenceCatalogEntry entry);

    bool CanMutate(ReferenceCatalogEntry entry);
}

public sealed class ReferenceCatalogAdminService(HRCoreDbContext db) : IReferenceCatalogAdminService
{
    public async Task<IReadOnlyList<ReferenceCatalogListItem>> ListAsync(
        CatalogKind kind,
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.MaxPageSize);

        var merged = await LoadMergedEntriesAsync(kind, ct);
        var filtered = merged.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filtered = filtered.Where(e =>
                e.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                e.NameAr.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (e.NameEn != null && e.NameEn.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (isActive is bool active)
            filtered = filtered.Where(e => e.IsActive == active);

        return filtered
            .OrderBy(e => e.Code, StringComparer.OrdinalIgnoreCase)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToListItem)
            .ToList();
    }

    public async Task<ReferenceCatalogEntry?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        // PLAN-48: the national read path (own or national).
        return await db.ReferenceCatalogEntries
            .OwnOrNational(CurrentTenantId())
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
    }

    public async Task<(ReferenceCatalogEntry? Entry, string? Error)> CreateAsync(
        CatalogKind kind,
        string code,
        string nameAr,
        string? nameEn,
        DateTime? validFrom,
        DateTime? validTo,
        CancellationToken ct = default)
    {
        code = code.Trim();
        nameAr = nameAr.Trim();
        nameEn = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim();

        if (string.IsNullOrWhiteSpace(code))
            return (null, "رمز المرجع مطلوب.");
        if (string.IsNullOrWhiteSpace(nameAr))
            return (null, "الاسم بالعربية مطلوب.");

        var tenantId = CurrentTenantId();
        var exists = await db.ReferenceCatalogEntries
            .AnyAsync(e => e.TenantId == tenantId && e.CatalogKind == kind && e.Code == code, ct);
        if (exists)
            return (null, $"الرمز '{code}' موجود مسبقاً لهذا النوع.");

        var entry = new ReferenceCatalogEntry
        {
            TenantId = tenantId,
            CatalogKind = kind,
            Code = code,
            NameAr = nameAr,
            NameEn = nameEn,
            ValidFrom = validFrom,
            ValidTo = validTo,
            IsActive = true
        };

        var dateError = ReferenceDataLifecycleService.ValidateEffectiveDates(entry);
        if (!dateError.Success)
            return (null, dateError.Error);

        // PLAN-85 (P-9, G-COD-14): an agency's own codes of a kind take the place of the national ones, so its first own code brings the
        // national rows of the kind along — in one transaction: nobody loses «BACH» by adding a code.
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
                ? await db.Database.BeginTransactionAsync(ct)
                : null;
            if (tenantId != TenantDefaults.DefaultTenantId
                && !await db.ReferenceCatalogEntries.AnyAsync(e => e.TenantId == tenantId && e.CatalogKind == kind, ct))
                await MdmReferenceSeeder.CopySubsetAsync(db, TenantDefaults.DefaultTenantId, tenantId, [kind.ToString()], ct);

            // The new code itself wins over a national one of the same name.
            var copied = await db.ReferenceCatalogEntries
                .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.CatalogKind == kind && e.Code == code, ct);
            if (copied is null)
            {
                db.ReferenceCatalogEntries.Add(entry);
            }
            else
            {
                (copied.NameAr, copied.NameEn, copied.ValidFrom, copied.ValidTo) = (nameAr, nameEn, validFrom, validTo);
                (copied.IsActive, copied.ReplacedByCode, copied.SourceAuthority) = (true, null, null);
                entry = copied;
            }

            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(ct);
        });
        return (entry, null);
    }

    public async Task<(ReferenceCatalogEntry? Entry, string? Error)> UpdateAsync(
        Guid id,
        string nameAr,
        string? nameEn,
        DateTime? validFrom,
        DateTime? validTo,
        CancellationToken ct = default)
    {
        var entry = await db.ReferenceCatalogEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
            return (null, "السجل غير موجود.");
        if (!CanMutate(entry))
            return (null, "لا يمكن تعديل سجل المرجع الوطني (المنصة) — أنشئ نسخة محلية برمز جديد.");

        nameAr = nameAr.Trim();
        nameEn = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim();
        if (string.IsNullOrWhiteSpace(nameAr))
            return (null, "الاسم بالعربية مطلوب.");

        entry.NameAr = nameAr;
        entry.NameEn = nameEn;
        entry.ValidFrom = validFrom;
        entry.ValidTo = validTo;
        entry.Version++;

        var dateError = ReferenceDataLifecycleService.ValidateEffectiveDates(entry);
        if (!dateError.Success)
            return (null, dateError.Error);

        await db.SaveChangesAsync(ct);
        return (entry, null);
    }

    public async Task<(bool Success, string? Error)> DeactivateAsync(
        Guid id,
        string? replacedByCode,
        CancellationToken ct = default)
    {
        var entry = await db.ReferenceCatalogEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
            return (false, "السجل غير موجود.");
        if (!CanMutate(entry))
            return (false, "لا يمكن تعطيل سجل المرجع الوطني (المنصة).");

        var impact = await AnalyzeImpactAsync(id, ct);
        if (impact.Any(i => i.AffectedCount > 0))
        {
            var summary = string.Join("، ", impact.Select(i => $"{EntityTypeNamesAr.Get(i.Entity)}: {i.AffectedCount}"));
            return (false, $"لا يمكن التعطيل — السجل مستخدم في: {summary}. لإنهاء العمل به حدّد «صالح حتى».");
        }

        replacedByCode = string.IsNullOrWhiteSpace(replacedByCode) ? null : replacedByCode.Trim();
        if (replacedByCode is not null)
        {
            if (string.Equals(replacedByCode, entry.Code, StringComparison.OrdinalIgnoreCase))
                return (false, "لا يمكن استبدال الرمز بنفسه.");

            if (!await ActiveReplacementExistsAsync(entry.CatalogKind, replacedByCode, ct))
                return (false, "رمز الاستبدال غير موجود أو غير نشط.");
        }

        var result = ReferenceDataLifecycleService.TryDeactivate(entry, replacedByCode);
        if (!result.Success)
            return result;

        await db.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> ReactivateAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await db.ReferenceCatalogEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
            return (false, "السجل غير موجود.");
        if (!CanMutate(entry))
            return (false, "لا يمكن إعادة تفعيل سجل المرجع الوطني (المنصة).");

        var result = ReferenceDataLifecycleService.TryReactivate(entry);
        if (!result.Success)
            return result;

        await db.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<IReadOnlyList<ReferenceImpactAnalyzer.ImpactResult>> AnalyzeImpactAsync(
        Guid id,
        CancellationToken ct = default)
    {
        // PLAN-48: a national entry's impact is counted in the session's own data.
        var entry = await db.ReferenceCatalogEntries
            .OwnOrNational(CurrentTenantId())
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
            return [];

        return await ReferenceImpactAnalyzer.AnalyzeAsync(entry, CountByCodeAsync, ct);
    }

    /// <summary>
    /// A national row. For another agency: every row of the default one. In the default agency itself (PLAN-85, P-9): the rows of the national
    /// pack; what the agency added beside them is its own, and it corrects, stops and brings back its own.
    /// </summary>
    public bool IsPlatformOwned(ReferenceCatalogEntry entry) =>
        entry.TenantId == TenantDefaults.DefaultTenantId
        && (CurrentTenantId() != TenantDefaults.DefaultTenantId || entry.SourceAuthority == SeedPackIds.NationalMdmSyria);

    public bool CanMutate(ReferenceCatalogEntry entry) =>
        !IsPlatformOwned(entry) && entry.TenantId == CurrentTenantId();

    private ReferenceCatalogListItem ToListItem(ReferenceCatalogEntry entry) =>
        new(entry, IsPlatformOwned(entry), CanMutate(entry));

    private async Task<IReadOnlyList<ReferenceCatalogEntry>> LoadMergedEntriesAsync(
        CatalogKind kind,
        CancellationToken ct)
    {
        var tenantId = CurrentTenantId();

        // PLAN-48: the national read path; the first row per code wins, own first.
        var all = await db.ReferenceCatalogEntries
            .OwnOrNational(tenantId)
            .AsNoTracking()
            .Where(e => e.CatalogKind == kind)
            .ToListAsync(ct);
        return all
            .GroupBy(e => e.Code, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(e => e.TenantId == tenantId ? 0 : 1).First())
            .ToList();
    }

    private Guid CurrentTenantId() => db.CurrentTenantId ?? TenantDefaults.DefaultTenantId;

    private async Task<bool> ActiveReplacementExistsAsync(
        CatalogKind kind,
        string code,
        CancellationToken ct)
    {
        // PLAN-48: the national read path (an agency may name a national replacement code).
        return await db.ReferenceCatalogEntries
            .OwnOrNational(CurrentTenantId())
            .AsNoTracking()
            .AnyAsync(e =>
                e.CatalogKind == kind &&
                e.Code == code &&
                e.IsActive,
                ct);
    }

    private Task<int> CountByCodeAsync(string entity, string code, CancellationToken ct) =>
        ReferenceUsageCounter.CountAsync(db, entity, code, ct);
}
