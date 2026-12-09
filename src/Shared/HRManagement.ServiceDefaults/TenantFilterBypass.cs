using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-69 (P-10): the purpose left. Background work, maintenance and provisioning run inside each agency (TenantScope) and lost theirs
/// (with the two that no code used); the seeds write each agency inside it (P-6) and lost SeedInitialization; the careers portal reads
/// in the declared public scope or inside an agency (P-7, <see cref="TenantFilterBypass.ForPublicCareers{T}"/>) and lost
/// PublicCareersPortal. A purpose this plan empties is removed, not kept for later.
/// </summary>
public enum SystemTenantBypassPurpose
{

    /// <summary>
    /// PLAN-48: the one read path of the national shared tables (<c>OwnOrNational</c>, <c>NationalOnly</c> in
    /// <see cref="NationalScopeQueryExtensions"/>). Never pass it at a call site: those two methods use it with an explicit
    /// tenant predicate.
    /// </summary>
    NationalSharedRead
}

/// <summary>
/// Sanctioned bypass for EF tenant query filters (TEN-002). Requires platform-admin with active enter-tenant session.
/// </summary>
public static class TenantFilterBypass
{
    public static IQueryable<T> IgnoreTenantFilter<T>(
        this IQueryable<T> query,
        ITenantContext tenantContext)
        where T : class
    {
        if (!tenantContext.IsPlatformOperator)
        {
            throw new UnauthorizedAccessException(
                "Tenant filter bypass requires the platform-admin role.");
        }

        if (!tenantContext.IsPlatformImpersonating)
        {
            throw new UnauthorizedAccessException(
                "Tenant filter bypass requires an active platform enter-tenant session.");
        }

        return query.IgnoreQueryFilters();
    }

    /// <summary>
    /// PLAN-69 (P-4, P-7): the careers portal's public reads (the listing, a posting's and a competition's pages, the published
    /// results). Inside the declared public scope (<see cref="TenantIdFlow.EnterPublicScope"/>) EF's tenant filter has no agency to
    /// compare, so it is lifted here and row-level security admits only what <c>careers_public_read</c> publishes (the code keeps its
    /// own published-to-the-public predicates on top). Inside an agency (a candidate's session, an apply after the posting gave its
    /// agency, staff) the query is returned unchanged: the agency's filter and policy apply.
    /// </summary>
    public static IQueryable<T> ForPublicCareers<T>(this IQueryable<T> query)
        where T : class =>
        TenantIdFlow.IsPublicScope ? query.IgnoreQueryFilters() : query;

    /// <summary>
    /// Cross-tenant system work that has no interactive principal, such as deterministic seeding
    /// and durable background queues. Keep the purpose explicit at every call site so a request
    /// handler cannot acquire a silent, generic bypass.
    /// </summary>
    public static IQueryable<T> IgnoreTenantFilterForSystem<T>(
        this IQueryable<T> query,
        SystemTenantBypassPurpose purpose)
        where T : class
    {
        if (!Enum.IsDefined(purpose))
            throw new ArgumentOutOfRangeException(nameof(purpose));

        return query.IgnoreQueryFilters();
    }
}
