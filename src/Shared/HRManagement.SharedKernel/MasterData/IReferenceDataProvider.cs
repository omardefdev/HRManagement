namespace HRManagement.SharedKernel.MasterData;

/// <summary>MDM-001: abstraction for querying national reference catalog entries.</summary>
public interface IReferenceDataProvider
{
    Task<ReferenceCatalogEntry?> GetByCodeAsync(CatalogKind kind, string code, CancellationToken ct = default);

    Task<IReadOnlyList<ReferenceCatalogEntry>> ListActiveAsync(CatalogKind kind, CancellationToken ct = default);

    /// <summary>
    /// Resolves the effective entry for a given code at <paramref name="asOfDate"/>,
    /// following the <see cref="ReferenceCatalogEntry.ReplacedByCode"/> chain.
    /// </summary>
    Task<ReferenceCatalogEntry?> ResolveEffectiveAsync(CatalogKind kind, string code, DateTime asOfDate, CancellationToken ct = default);

    Task<IReadOnlyList<ReferenceCatalogEntry>> SearchActiveAsync(
        CatalogKind kind,
        string? query,
        int skip,
        int take,
        CancellationToken ct = default);

    /// <summary>PLAN-85 (P-5): <see cref="SearchActiveAsync"/> among the codes in force on <paramref name="day"/> only.</summary>
    Task<IReadOnlyList<ReferenceCatalogEntry>> SearchInForceAsync(
        CatalogKind kind,
        string? query,
        DateOnly day,
        int skip,
        int take,
        CancellationToken ct = default) =>
        SearchActiveAsync(kind, query, skip, take, ct);
}
