using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// PLAN-69 (P-5, D-69-1): one agency a service knows. A global table (<c>KnownTenants</c>): no <c>TenantId</c> column, so neither
/// TEN-002C's hardening nor EF's tenant filter applies; the agency's id is the key. System work loops over the active rows
/// (<see cref="TenantScope.RunForEachAsync"/>), each agency inside its own session. HR.Core keeps no copy: its <c>Tenants</c>
/// table is the registry (<see cref="TenantsTableKnownTenantSource{TContext}"/>).
/// </summary>
public sealed class KnownTenant
{
    public Guid Id { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>How the service first learnt the agency (<see cref="KnownTenantSources"/>).</summary>
    [MaxLength(32)]
    public string Source { get; set; } = "";

    public DateTime FirstSeenAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>The ways a service learns an agency (P-5).</summary>
public static class KnownTenantSources
{
    /// <summary>The national tenant, registered at every start.</summary>
    public const string National = "national";

    /// <summary>An agency the service's global <c>AuditLogs</c> already names (data written before PLAN-69), read at start.</summary>
    public const string AuditLog = "audit-log";

    /// <summary>An agency a save of this service writes rows for, registered at its first save (seeders included).</summary>
    public const string Write = "write";

    /// <summary>HR.Core's <c>IAgencyOnboarded</c>.</summary>
    public const string AgencyOnboarded = "agency-onboarded";

    /// <summary>HR.Core's list of agencies (<c>GET api/internal/agencies</c>), at start and once a day.</summary>
    public const string HrCoreReconciliation = "hr-core";
}

public static class KnownTenantModel
{
    public const string TableName = "KnownTenants";

    /// <summary>Maps <see cref="KnownTenant"/> (call from the service context's <c>OnModelCreating</c>).</summary>
    public static ModelBuilder ConfigureKnownTenants(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<KnownTenant>(entity =>
        {
            entity.ToTable(TableName);
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Source).HasMaxLength(32);
            entity.HasIndex(e => e.IsActive);
        });
        return modelBuilder;
    }
}

/// <summary>The active agencies a service's system work loops over.</summary>
public interface IKnownTenantSource
{
    Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// PLAN-69 (review): every known agency, active or not — for the data-lifecycle jobs (retention, deliveries owed, scans and purges,
    /// receipts' retention), which owe their work to an agency that stopped as much as to one that runs.
    /// </summary>
    Task<IReadOnlyList<Guid>> AllTenantIdsAsync(CancellationToken cancellationToken) => ActiveTenantIdsAsync(cancellationToken);
}

/// <summary>Registers an agency in the service's <c>KnownTenants</c> (idempotent; a state only changes with <paramref name="isActive"/>).</summary>
public interface IKnownTenantRegistry
{
    Task RegisterAsync(Guid tenantId, string source, bool? isActive = null, CancellationToken cancellationToken = default);
}

/// <summary>The registry of a service that maps <see cref="KnownTenant"/>.</summary>
public sealed class DbKnownTenantRegistry<TContext>(TContext db) : IKnownTenantSource, IKnownTenantRegistry
    where TContext : DbContext
{
    public async Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) =>
        await db.Set<KnownTenant>().AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> AllTenantIdsAsync(CancellationToken cancellationToken) =>
        await db.Set<KnownTenant>().AsNoTracking()
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public Task RegisterAsync(Guid tenantId, string source, bool? isActive = null, CancellationToken cancellationToken = default) =>
        KnownTenantWrites.UpsertAsync(db, tenantId, source, isActive, cancellationToken);
}

/// <summary>HR.Core's registry is its own <c>Tenants</c> table (global, excluded from row-level security by name).</summary>
public sealed class TenantsTableKnownTenantSource<TContext>(TContext db) : IKnownTenantSource
    where TContext : DbContext
{
    public async Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) =>
        await db.Set<Tenant>().AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> AllTenantIdsAsync(CancellationToken cancellationToken) =>
        await db.Set<Tenant>().AsNoTracking()
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
}

/// <summary>The upsert of one agency, shared by the registry, the start-up registration and the first save of an agency.</summary>
public static class KnownTenantWrites
{
    /// <summary>Agencies this process already registered, per context type (one database each).</summary>
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, byte>> Seen = new(StringComparer.Ordinal);

    public static async Task UpsertAsync(DbContext db, Guid tenantId, string source, bool? isActive, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || !db.Database.IsRelational())
            return;
        var now = DateTime.UtcNow;
        if (isActive is bool active)
        {
            // HR.Core's reconciliation decides the state; a row it does not change is not touched.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                VALUES ({tenantId}, {active}, {source}, {now}, {now})
                ON CONFLICT ("Id") DO UPDATE SET "IsActive" = EXCLUDED."IsActive", "UpdatedAtUtc" = EXCLUDED."UpdatedAtUtc"
                WHERE "KnownTenants"."IsActive" <> EXCLUDED."IsActive"
                """,
                cancellationToken);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                VALUES ({tenantId}, {true}, {source}, {now}, {now})
                ON CONFLICT ("Id") DO NOTHING
                """,
                cancellationToken);
        }

        if (db.Database.CurrentTransaction is null)
            SeenBy(db).TryAdd(tenantId, 0);
    }

    /// <summary>
    /// The first save of an agency's rows registers the agency (a seeder that creates an agency registers it at once). Called by
    /// <see cref="TenantIdStampInterceptor"/> for the agencies of the rows it stamps; a context without <c>KnownTenants</c>
    /// (HR.Core) is skipped, and an agency this process registered before costs nothing.
    /// </summary>
    public static void RegisterWritten(DbContext db, IEnumerable<Guid> tenantIds)
    {
        if (!db.Database.IsRelational() || db.Model.FindEntityType(typeof(KnownTenant)) is null)
            return;
        var seen = SeenBy(db);
        foreach (var tenantId in tenantIds.Distinct())
        {
            if (tenantId == Guid.Empty || seen.ContainsKey(tenantId))
                continue;
            // Registered once it is durable: a row that exists is remembered; one inserted inside a transaction that may still roll
            // back is looked up again at the next save.
            if (db.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM "KnownTenants" WHERE "Id" = {tenantId}) AS "Value" """).Single())
            {
                seen.TryAdd(tenantId, 0);
                continue;
            }
            var now = DateTime.UtcNow;
            db.Database.ExecuteSqlInterpolated(
                $"""
                INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                VALUES ({tenantId}, {true}, {KnownTenantSources.Write}, {now}, {now})
                ON CONFLICT ("Id") DO NOTHING
                """);
            if (db.Database.CurrentTransaction is null)
                seen.TryAdd(tenantId, 0);
        }
    }

    public static async Task RegisterWrittenAsync(DbContext db, IEnumerable<Guid> tenantIds, CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational() || db.Model.FindEntityType(typeof(KnownTenant)) is null)
            return;
        var seen = SeenBy(db);
        foreach (var tenantId in tenantIds.Distinct())
        {
            if (tenantId == Guid.Empty || seen.ContainsKey(tenantId))
                continue;
            if (await db.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM "KnownTenants" WHERE "Id" = {tenantId}) AS "Value" """)
                    .SingleAsync(cancellationToken))
            {
                seen.TryAdd(tenantId, 0);
                continue;
            }
            var now = DateTime.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                VALUES ({tenantId}, {true}, {KnownTenantSources.Write}, {now}, {now})
                ON CONFLICT ("Id") DO NOTHING
                """,
                cancellationToken);
            if (db.Database.CurrentTransaction is null)
                seen.TryAdd(tenantId, 0);
        }
    }

    private static ConcurrentDictionary<Guid, byte> SeenBy(DbContext db) =>
        Seen.GetOrAdd(db.GetType().FullName ?? db.GetType().Name, static _ => new ConcurrentDictionary<Guid, byte>());
}

/// <summary>HR.Core's list of agencies and their states, for the daily reconciliation (P-5).</summary>
public sealed record KnownAgencyDto(Guid Id, bool IsActive);

/// <summary>Reads HR.Core's <c>GET api/internal/agencies</c> with the service's own client-credentials token.</summary>
public interface IHrCoreAgencyDirectory
{
    Task<IReadOnlyList<KnownAgencyDto>> ListAsync(CancellationToken cancellationToken);
}

public sealed class HttpHrCoreAgencyDirectory(IHttpClientFactory httpClientFactory) : IHrCoreAgencyDirectory
{
    public const string ClientName = "HrCoreAgencyDirectory";
    public const string Path = "api/internal/agencies";

    public async Task<IReadOnlyList<KnownAgencyDto>> ListAsync(CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ClientName);
        var agencies = await client.GetFromJsonAsync<List<KnownAgencyDto>>(Path, cancellationToken);
        return agencies ?? [];
    }
}

/// <summary>
/// The national tenant and the agencies the service's data already names, at every start; then HR.Core's list at start and once a
/// day where the service has a client for it (a service that cannot reach HR.Core works on what it knows and retries). Touches only
/// global tables (<c>KnownTenants</c>, <c>AuditLogs</c>): a global job.
/// </summary>
public sealed class KnownTenantRegistrationService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<KnownTenantRegistrationService> logger) : BackgroundService
{
    public const string ReconcileIntervalHoursKey = "KnownTenants:ReconcileIntervalHours";
    public const string RetryMinutesKey = "KnownTenants:RetryMinutes";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RegisterAtStartAsync(stoppingToken);
        var interval = TimeSpan.FromHours(Math.Max(1, configuration.GetValue(ReconcileIntervalHoursKey, 24)));
        var retry = TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue(RetryMinutesKey, 5)));
        while (!stoppingToken.IsCancellationRequested)
        {
            var next = await ReconcileAsync(stoppingToken) ? interval : retry;
            try
            {
                await Task.Delay(next, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    internal async Task RegisterAtStartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var registry = scope.ServiceProvider.GetRequiredService<IKnownTenantRegistry>();
            await registry.RegisterAsync(NationalTenant.Id, KnownTenantSources.National, cancellationToken: cancellationToken);
            var db = scope.ServiceProvider.GetService<DbContext>();
            if (db?.Model.FindEntityType(typeof(EntityAuditLog)) is not null)
            {
                // AuditLogs is global (excluded from row-level security by name): it names every agency this service saved for.
                var named = await db.Set<EntityAuditLog>().AsNoTracking()
                    .Where(a => a.TenantId != Guid.Empty)
                    .Select(a => a.TenantId)
                    .Distinct()
                    .ToListAsync(cancellationToken);
                foreach (var tenantId in named)
                    await registry.RegisterAsync(tenantId, KnownTenantSources.AuditLog, cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Known agencies: the registration at start failed; system work loops over what is registered.");
        }
    }

    internal async Task<bool> ReconcileAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetService<IHrCoreAgencyDirectory>();
        if (directory is null)
            return true;
        try
        {
            var agencies = await directory.ListAsync(cancellationToken);
            var registry = scope.ServiceProvider.GetRequiredService<IKnownTenantRegistry>();
            foreach (var agency in agencies)
                await registry.RegisterAsync(agency.Id, KnownTenantSources.HrCoreReconciliation, agency.IsActive, cancellationToken);
            logger.LogInformation("Known agencies: reconciled {Count} agencies with HR.Core.", agencies.Count);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Known agencies: HR.Core's list could not be read; retrying later with what is registered.");
            return false;
        }
    }
}

public static class KnownTenantServiceCollectionExtensions
{
    /// <summary>
    /// PLAN-69 (P-5): the registry of a service that maps <see cref="KnownTenant"/> in <typeparamref name="TContext"/> (and registers
    /// the <c>DbContext</c> alias the start-up registration reads), with the start-up and daily registration.
    /// </summary>
    public static IServiceCollection AddKnownTenants<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        services.TryAddScoped<DbKnownTenantRegistry<TContext>>();
        services.TryAddScoped<IKnownTenantSource>(sp => sp.GetRequiredService<DbKnownTenantRegistry<TContext>>());
        services.TryAddScoped<IKnownTenantRegistry>(sp => sp.GetRequiredService<DbKnownTenantRegistry<TContext>>());
        services.AddHostedService<KnownTenantRegistrationService>();
        return services;
    }

    /// <summary>HR.Core: the loops read its <c>Tenants</c> table.</summary>
    public static IServiceCollection AddTenantsTableAsKnownTenants<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        services.TryAddScoped<IKnownTenantSource, TenantsTableKnownTenantSource<TContext>>();
        return services;
    }

    /// <summary>
    /// The daily reconciliation's client: HR.Core directly (<c>Integration:HrCoreBaseUrl</c>), with the service's token (its HR.Core
    /// scope gives the audience <c>api-hr-core</c>), as the other HR.Core clients.
    /// </summary>
    public static IServiceCollection AddHrCoreAgencyDirectory(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceAuthenticatedClient(
            HttpHrCoreAgencyDirectory.ClientName,
            HRManagement.ServiceDefaults.Integration.HrCoreEndpoint.RequireBaseUri(configuration));
        services.TryAddScoped<IHrCoreAgencyDirectory, HttpHrCoreAgencyDirectory>();
        return services;
    }
}
