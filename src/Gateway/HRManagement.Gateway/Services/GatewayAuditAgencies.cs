using HRManagement.Gateway.Data;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRManagement.Gateway.Services;

/// <summary>
/// PLAN-69 (P-5): the gateway's audit under row-level security. Every row lives in an agency (<c>tenant_isolation</c> admits no row
/// without one): a request without an agency (anonymous, a platform admin outside a session) is kept under the platform (national)
/// tenant and marked <c>WithoutAgency</c>, so nothing is lost and an agency's auditor still never sees it. The gateway's audit
/// context takes its agency from <see cref="TenantIdFlow"/> only (<see cref="FlowTenantContext"/>): a reader of one agency enters
/// it; a reader of every agency (the platform's search, the chain's verification, the SIEM detector, the WORM export, the retention)
/// loops over the agencies the gateway knows (<c>KnownTenants</c>, registered by the writers before they write).
/// </summary>
public static class GatewayAuditAgencies
{
    /// <summary>The agency a row is written in.</summary>
    public static Guid Of(Guid? tenantId) => tenantId is Guid id && id != Guid.Empty ? id : NationalTenant.Id;

    /// <summary>True when the request named no agency.</summary>
    public static bool IsWithout(Guid? tenantId) => tenantId is not Guid id || id == Guid.Empty;

    /// <summary>
    /// Reads every agency's rows, each agency in a scope (and a context) of its own; fails if one agency failed. The reader also names
    /// the agency in its predicate, so a session the policies do not apply to (the administrator) reads each row once.
    /// </summary>
    public static async Task<List<T>> ReadAllAsync<T>(
        IServiceScopeFactory scopes,
        string job,
        Func<GatewayAuditDbContext, Guid, CancellationToken, Task<IReadOnlyCollection<T>>> read,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        var all = new List<T>();
        var run = await TenantScope.RunForEachAsync(scopes, job, async (sp, tenantId, ct) =>
        {
            var rows = await read(sp.GetRequiredService<GatewayAuditDbContext>(), tenantId, ct);
            all.AddRange(rows);
        }, cancellationToken, logger, includeInactive: true);
        if (run.Failed.Count > 0)
            throw new InvalidOperationException($"{job}: {run.Failed.Count} agency(ies) could not be read.");
        return all;
    }
}

/// <summary>PLAN-69: the gateway audit context's own session interceptor (its agency from TenantIdFlow only).</summary>
public sealed record GatewayAuditTenantSession(HRManagement.ServiceDefaults.NpgsqlTenantSessionInterceptor Interceptor);
