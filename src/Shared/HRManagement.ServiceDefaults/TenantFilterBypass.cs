using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-69 (P-10): the purposes left. Background work, maintenance and provisioning run inside each agency (TenantScope) and lost theirs
/// (with the two that no code used); the seeds write each agency inside it (P-6) and lost SeedInitialization; a purpose this plan
/// empties is removed, not kept for later.
/// </summary>
public enum SystemTenantBypassPurpose
{
    PublicCareersPortal,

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
