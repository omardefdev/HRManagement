using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRManagement.ServiceDefaults;

public static class TenantContextServiceCollectionExtensions
{
    /// <summary>Registers <see cref="ITenantContext"/> and tenant EF interceptors (TEN-001/002).</summary>
    public static IServiceCollection AddTenantContext(this IServiceCollection services)
    {
        // Singleton: resolves tenant per request via IHttpContextAccessor / TenantIdFlow (safe with DbContext pooling).
        services.AddMemoryCache();
        services.AddSingleton<ITenantContext, TenantContext>();
        services.AddSingleton<IPlatformTenantSessionStore, MemoryPlatformTenantSessionStore>();
        services.AddSingleton<TenantIdStampInterceptor>();
        // PLAN-69 (P-4): the agency on every command; Database:Rls:ThrowOnMissingTenant refuses a command on a tenant table without one.
        services.AddSingleton(sp => new NpgsqlTenantSessionInterceptor(
            sp.GetRequiredService<ITenantContext>(),
            TenantSession.ThrowOnMissingTenant(sp.GetService<IConfiguration>()),
            sp.GetService<ILogger<NpgsqlTenantSessionInterceptor>>()));
        return services;
    }
}
