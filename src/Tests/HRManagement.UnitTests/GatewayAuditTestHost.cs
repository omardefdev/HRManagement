using HRManagement.Gateway.Data;
using HRManagement.Gateway.Services;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.TestSupport.GatewayAudit;

/// <summary>
/// PLAN-69 (P-5): the gateway's audit search reads every agency the gateway knows, each in a scope of its own. For a test database this
/// builds those scopes over the test's context and knows the agencies of its rows (the writer keeps a row with no agency under the
/// platform tenant, marked WithoutAgency: see <see cref="Row"/>).
/// </summary>
internal static class GatewayAuditTestHost
{
    private sealed class FixedSource(IReadOnlyList<Guid> tenants) : IKnownTenantSource
    {
        public Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) => Task.FromResult(tenants);
    }

    public static GatewayAuditQueryService QueryService(GatewayAuditDbContext db)
    {
        var agencies = db.AuditEntries.Select(e => e.TenantId!.Value).Distinct().ToList();
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IKnownTenantSource>(new FixedSource(agencies));
        return new GatewayAuditQueryService(db, services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    /// <summary>The agencies a test's gateway knows (the registry the per-agency readers loop over).</summary>
    public static IServiceCollection AddKnownAgencies(this IServiceCollection services, params Guid[] agencies)
    {
        services.AddSingleton<IKnownTenantSource>(new FixedSource(agencies));
        return services;
    }

    /// <summary>What the gateway's writer stores since PLAN-69 for a request with or without an agency.</summary>
    public static HRManagement.Gateway.Models.GatewayAuditEntry Row(HRManagement.Gateway.Models.GatewayAuditEntry entry)
    {
        if (entry.TenantId is null || entry.TenantId == Guid.Empty)
        {
            entry.TenantId = NationalTenant.Id;
            entry.WithoutAgency = true;
        }

        return entry;
    }
}
