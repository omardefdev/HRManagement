using HR.Core.Domain.Entities;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Data.Interceptors;
using HRManagement.Gateway.Data;
using HRManagement.Gateway.Models;
using HRManagement.Gateway.Services;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-5) on PostgreSQL, as a real application role (NOSUPERUSER NOBYPASSRLS, owner of nothing) under TEN-002C's forced row
/// security: system work runs inside each known agency (TenantScope) with no bypass — HR.Core's file-reference outbox and org-unit
/// maintenance for two agencies; a pass outside the loop sees nothing and, with the test stacks' setting, is refused by name; the
/// gateway's audit keeps every row (two agencies and the requests with no agency), and its chain verifies across agencies; the
/// gateway's OPS069 migration, run as a non-superuser owner, moves the chain's head into its state and registers the agencies.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069SystemWorkPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid AgencyA = Guid.Parse("a0000001-0000-4000-8000-000000006901");
    private static readonly Guid AgencyB = Guid.Parse("b0000002-0000-4000-8000-000000006902");

    private sealed class RecordingDelivery : ITenantFileReferenceDelivery
    {
        public List<(Guid Tenant, Guid File)> Calls { get; } = [];

        public Task RegisterReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default)
        {
            Calls.Add((tenantId, fileId));
            return Task.CompletedTask;
        }

        public Task ReleaseReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default)
        {
            Calls.Add((tenantId, fileId));
            return Task.CompletedTask;
        }
    }

    /// <summary>HR.Core's services as the application role, with its registry of agencies (Tenants) and the test stacks' setting.</summary>
    private static ServiceProvider HrCoreProvider(string app)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TenantSession.ThrowOnMissingTenantKey] = "true" })
            .Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddSingleton<PublishedPolicyImmutabilityInterceptor>();
        services.AddDbContext<HRCoreDbContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(HRCoreDbContext).Assembly.GetName().Name))
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<PublishedPolicyImmutabilityInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddTenantsTableAsKnownTenants<HRCoreDbContext>();
        services.AddScoped<OrgUnitPathService>();
        return services.BuildServiceProvider();
    }

    private static async Task<(string Admin, string App)> HrCoreAsync(PostgreSqlFixture postgres, string name)
    {
        var admin = await Pol047Pg.MigratedAsync(postgres, "o69" + name);
        await using (var db = Pol047Pg.AdminContext(admin))
        {
            db.Tenants.AddRange(
                new Tenant { Id = AgencyA, Code = "O69A", NameAr = "أ", NameEn = "A", IsActive = true },
                new Tenant { Id = AgencyB, Code = "O69B", NameAr = "ب", NameEn = "B", IsActive = true });
            await db.SaveChangesAsync();
        }

        var app = await Pol047Pg.ForcedAppAsync(postgres, admin);
        return (admin, app);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_file_reference_outbox_is_delivered_inside_each_agency_and_a_pass_outside_the_loop_is_refused_by_name()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await HrCoreAsync(fixture, "fro");
        var fileA = Guid.NewGuid();
        var fileB = Guid.NewGuid();
        await using (var db = Pol047Pg.AdminContext(admin))
        {
            db.FileReferenceOutbox.AddRange(
                new FileReferenceOutboxMessage { TenantId = AgencyA, FileId = fileA, HolderKey = "hr-core:X:a:FileId", Operation = FileReferenceOutboxOps.Register, NextAttemptAt = DateTime.UtcNow.AddMinutes(-1) },
                new FileReferenceOutboxMessage { TenantId = AgencyB, FileId = fileB, HolderKey = "hr-core:X:b:FileId", Operation = FileReferenceOutboxOps.Register, NextAttemptAt = DateTime.UtcNow.AddMinutes(-1) });
            await db.SaveChangesAsync();
        }

        await using var provider = HrCoreProvider(app);

        // Outside the loop (no agency): the job's old shape. Refused by name on a test stack; nothing is read or sent.
        TenantIdFlow.Set(null);
        var outside = new RecordingDelivery();
        await using (var scope = provider.CreateAsyncScope())
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                FileReferenceOutboxDispatcherJob<HRCoreDbContext>.ProcessBatchAsync(
                    scope.ServiceProvider.GetRequiredService<HRCoreDbContext>(), outside, CancellationToken.None));
            Assert.Contains("\"FileReferenceOutbox\"", refused.Message, StringComparison.Ordinal);
        }

        Assert.Empty(outside.Calls);

        var delivery = new RecordingDelivery();
        var run = await TenantScope.RunForEachAsync(provider, "ops069-file-references",
            (sp, _, c) => FileReferenceOutboxDispatcherJob<HRCoreDbContext>.ProcessBatchAsync(sp.GetRequiredService<HRCoreDbContext>(), delivery, c),
            CancellationToken.None);

        Assert.Empty(run.Failed);
        Assert.Contains(AgencyA, run.Processed);
        Assert.Contains(AgencyB, run.Processed);
        Assert.Equal([(AgencyA, fileA), (AgencyB, fileB)], delivery.Calls.OrderBy(c => c.Tenant).ToList());
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "FileReferenceOutbox" WHERE "Status" = '{FileReferenceOutboxStatus.Succeeded}'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Org_unit_maintenance_repairs_each_agencys_paths_inside_that_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await HrCoreAsync(fixture, "org");
        var rootA = Guid.NewGuid();
        var childA = Guid.NewGuid();
        var rootB = Guid.NewGuid();
        await using (var db = Pol047Pg.AdminContext(admin))
        {
            db.OrgUnits.AddRange(
                new OrgUnit { Id = rootA, TenantId = AgencyA, Code = "O69-A", NameAr = "أ", MaterializedPath = "/stale/" },
                new OrgUnit { Id = childA, TenantId = AgencyA, Code = "O69-A1", NameAr = "أ1", ParentId = rootA, MaterializedPath = "/stale/" },
                new OrgUnit { Id = rootB, TenantId = AgencyB, Code = "O69-B", NameAr = "ب", MaterializedPath = "/stale/" });
            await db.SaveChangesAsync();
        }

        await using var provider = HrCoreProvider(app);
        var run = await TenantScope.RunForEachAsync(provider, "ops069-org-units",
            (sp, _, c) => sp.GetRequiredService<OrgUnitPathService>().RecomputeAllAsync(c), CancellationToken.None);

        Assert.Empty(run.Failed);
        Assert.Equal($"{OrgUnitPathService.SegmentMarker(rootA)}{childA:D}/",
            await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "MaterializedPath" FROM "OrgUnits" WHERE "Id" = '{childA}'"""));
        Assert.Equal(OrgUnitPathService.SegmentMarker(rootB),
            await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "MaterializedPath" FROM "OrgUnits" WHERE "Id" = '{rootB}'"""));
    }

    // ---------------------------------------------------------------- the gateway's audit

    private static ServiceProvider GatewayProvider(string app)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton(new GatewayAuditTenantSession(
            new NpgsqlTenantSessionInterceptor(FlowTenantContext.Instance, throwOnMissingTenant: true, logger: null)));
        services.AddDbContext<GatewayAuditDbContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(GatewayAuditDbContext).Assembly.GetName().Name))
            .AddInterceptors(sp.GetRequiredService<GatewayAuditTenantSession>().Interceptor));
        services.AddKnownTenants<GatewayAuditDbContext>();
        return services.BuildServiceProvider();
    }

    private static GatewayAuditEntry Entry(Guid? tenant, string correlation) => new()
    {
        OccurredAtUtc = DateTimeOffset.UtcNow,
        CorrelationId = correlation,
        Method = "GET",
        Path = "/ui/hr-core",
        QueryString = "",
        StatusCode = 200,
        Decision = "allowed",
        TenantId = tenant
    };

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_gateway_audit_keeps_every_row_and_its_chain_verifies_across_agencies()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69gw"));
        await using (var db = new GatewayAuditDbContext(new DbContextOptionsBuilder<GatewayAuditDbContext>()
                         .UseNpgsql(admin, n => n.MigrationsAssembly(typeof(GatewayAuditDbContext).Assembly.GetName().Name)).Options))
            await db.Database.MigrateAsync();
        var app = await Pol047Pg.ForcedAppAsync(fixture, admin);
        await using var provider = GatewayProvider(app);

        var queue = new GatewayAuditQueue(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<GatewayAuditQueue>.Instance,
            Options.Create(new AuditDurabilityOptions { OverflowPath = Path.Combine(Path.GetTempPath(), "ops069-" + Guid.NewGuid().ToString("N")), MaxRetries = 1 }));
        // Two batches: two agencies and the requests with no agency (anonymous, a platform admin outside a session).
        await queue.PersistWithRetryAsync([Entry(AgencyA, "a-1"), Entry(null, "none-1"), Entry(AgencyB, "b-1")], CancellationToken.None);
        await queue.PersistWithRetryAsync([Entry(AgencyB, "b-2"), Entry(null, "none-2")], CancellationToken.None);
        Assert.Equal(0, queue.DlqFileCount);

        // None is lost: the administrator counts five rows, the two without an agency under the platform tenant, marked.
        Assert.Equal(5L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM gateway_audit_entries"));
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM gateway_audit_entries WHERE "WithoutAgency" AND "TenantId" = '{NationalTenant.Id}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM gateway_audit_entries WHERE "TenantId" IS NULL"""));

        // The application role sees nothing without an agency, and an agency's rows inside it.
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(app, "SELECT count(*) FROM gateway_audit_entries"));
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(app, "SELECT count(*) FROM gateway_audit_entries", AgencyB));

        // The chain (one across agencies) verifies, read agency by agency.
        var verify = await new AuditChainVerifier(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AuditChainVerifier>.Instance)
            .VerifyAsync(CancellationToken.None);
        Assert.True(verify.Ok, verify.Error);
        Assert.Equal(5, verify.Checked);

        // The platform's search sees every row; agency B sees its own two; the national agency never sees the rows that had none.
        var search = new GatewayAuditQueryService(provider.GetRequiredService<GatewayAuditDbContext>(), provider.GetRequiredService<IServiceScopeFactory>());
        var platform = await search.SearchAsync(new GatewayAuditSearchRequest(), GatewayAuditScope.Platform, CancellationToken.None);
        Assert.Equal(5, platform.TotalCount);
        var agencyB = await search.SearchAsync(new GatewayAuditSearchRequest(), GatewayAuditScope.Tenant(AgencyB), CancellationToken.None);
        Assert.Equal(["b-1", "b-2"], agencyB.Items.Select(i => i.CorrelationId).Order(StringComparer.Ordinal).ToList());
        var national = await search.SearchAsync(new GatewayAuditSearchRequest(), GatewayAuditScope.Tenant(NationalTenant.Id), CancellationToken.None);
        Assert.Equal(0, national.TotalCount);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_gateway_migration_moves_the_chain_head_and_registers_the_agencies_as_a_non_superuser_owner()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69gm"));
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        var role = "o69_gw_migrator_" + Guid.NewGuid().ToString("N")[..8];
        var login = Guid.NewGuid().ToString("N");
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{login}';
            GRANT CONNECT ON DATABASE "{database}" TO {role};
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            """);
        var migrator = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = login }.ConnectionString;

        // The schema before PLAN-69, created by the migrator (the owner), with an older chain: agency A, the national tenant and a row
        // with no agency, sealed one after another.
        await using (var db = new GatewayAuditDbContext(new DbContextOptionsBuilder<GatewayAuditDbContext>()
                         .UseNpgsql(migrator, n => n.MigrationsAssembly(typeof(GatewayAuditDbContext).Assembly.GetName().Name)).Options))
        {
            await db.GetService<IMigrator>().MigrateAsync("20261208130000_PLAN68_RedactLinkTokensInAuditPaths");
        }

        await Pol047Pg.ExecAsync(migrator, $"""
            INSERT INTO gateway_audit_entries ("OccurredAtUtc","SequenceNumber","CorrelationId","Method","Path","QueryString","StatusCode","ElapsedMs","Decision","TenantId","ChainKey","PrevHash","EventHash")
            VALUES (now(), 1, 'c-1', 'GET', '/x', '', 200, 1, 'allowed', '{AgencyA}', 'default', 'GENESIS', 'h1'),
                   (now(), 2, 'c-2', 'GET', '/x', '', 200, 1, 'allowed', '{NationalTenant.Id}', 'default', 'h1', 'h2'),
                   (now(), 3, 'c-3', 'GET', '/x', '', 200, 1, 'allowed', NULL, 'default', 'h2', 'h3');
            INSERT INTO gateway_audit_chain_state ("ChainKey","LastSequence") VALUES ('default', 3);
            """);
        var harden = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(migrator, harden.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, "SELECT relforcerowsecurity FROM pg_class WHERE relname = 'gateway_audit_entries'"));

        await using (var db = new GatewayAuditDbContext(new DbContextOptionsBuilder<GatewayAuditDbContext>()
                         .UseNpgsql(migrator, n => n.MigrationsAssembly(typeof(GatewayAuditDbContext).Assembly.GetName().Name)).Options))
            await db.Database.MigrateAsync();

        Assert.Equal("h3", await Pol047Pg.ScalarAsync<string>(admin, """SELECT "LastEventHash" FROM gateway_audit_chain_state WHERE "ChainKey" = 'default'"""));
        Assert.Equal($"{NationalTenant.Id},{AgencyA}".Split(',').Order(StringComparer.Ordinal).ToList(),
            (await Pol047Pg.ScalarAsync<string>(admin, """SELECT string_agg("Id"::text, ',' ORDER BY "Id"::text) FROM "KnownTenants" """))
                .Split(',').Order(StringComparer.Ordinal).ToList());
        // FORCE is back on every audit table after the migration.
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin,
            "SELECT bool_and(relforcerowsecurity) FROM pg_class WHERE relname IN ('gateway_audit_entries', 'security_audit_events')"));
    }
}
