using Admin.Logistics.Infrastructure.Data;
using Auth.Directory.Infrastructure.Data;
using Compliance.Infrastructure.Data;
using Dev.Analytics.Infrastructure.Data;
using HR.Contracts.Infrastructure.Data;
using HR.Health.Infrastructure.Data;
using HR.Movements.Infrastructure.Data;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using IDCard.Infrastructure.Data;
using IT.Infra.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Payroll.Infrastructure.Data;
using Records.Archive.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-6) on PostgreSQL: every service's acceptance seed runs as a real application role (NOSUPERUSER NOBYPASSRLS, owner of
/// nothing) under TEN-002C's forced row security, with the test stacks' setting (a command on a tenant table without an agency
/// throws), twice: the first run writes the three agencies, each inside its own agency (no row with the empty agency), and the second
/// run writes nothing (the counts of every tenant table, agency by agency, are the same). HR.Core runs its real start-up (national
/// pack, acceptance pack, patches) in a test host; the others run their acceptance seeder as their Program.cs does. File.Storage's seed
/// also writes objects to the object store, so its run is the stacks' start (AC-OPS-69g).
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069SeedsPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly IReadOnlyList<Guid> Agencies = AcceptanceSeedCatalog.Agencies.Select(a => a.Id).ToList();

    /// <summary>The receipts the inbox wrote before PLAN-69 are the one table allowed to hold the empty agency (P-8); a seed writes none.</summary>
    private const string EmptyAgency = "00000000-0000-0000-0000-000000000000";

    private static IConfiguration TestStackConfiguration() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [TenantSession.ThrowOnMissingTenantKey] = "true" })
        .Build();

    private static ServiceProvider Provider<TContext>(string connection, bool asApplication) where TContext : DbContext
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TestStackConfiguration());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddDbContext<TContext>((sp, o) =>
        {
            o.UseNpgsql(connection, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name));
            if (asApplication)
                o.AddInterceptors(sp.GetRequiredService<TenantIdStampInterceptor>(), sp.GetRequiredService<NpgsqlTenantSessionInterceptor>());
        });
        return services.BuildServiceProvider();
    }

    /// <summary>A database migrated by the owner, hardened by TEN-002C, and the application role's connection to it.</summary>
    private async Task<(string Admin, string App)> HardenedAsync<TContext>(string name) where TContext : DbContext
    {
        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69seed_" + name + "_", 50));
        await using (var owner = Provider<TContext>(admin, asApplication: false))
        await using (var scope = owner.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync();
        var app = await Pol047Pg.ForcedAppAsync(fixture, admin);
        return (admin, app);
    }

    /// <summary>Every base table with a TenantId: its rows per agency, read as the owner (who sees them all).</summary>
    private static async Task<SortedDictionary<string, long>> CountsByAgencyAsync(string admin)
    {
        await using var conn = new NpgsqlConnection(admin);
        await conn.OpenAsync();
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand(
            """
            SELECT c.table_name FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = 'public' AND c.column_name = 'TenantId' ORDER BY 1
            """, conn))
        await using (var reader = await list.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                tables.Add(reader.GetString(0));
        }

        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            await using var count = new NpgsqlCommand($"""SELECT "TenantId"::text, count(*) FROM "{table}" GROUP BY 1""", conn);
            await using var reader = await count.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                counts[$"{table}|{reader.GetString(0)}"] = reader.GetInt64(1);
        }

        return counts;
    }

    private static void AssertEachAgencyAndNoEmptyAgency(string service, SortedDictionary<string, long> counts)
    {
        foreach (var agency in Agencies)
            Assert.True(counts.Any(c => c.Key.EndsWith("|" + agency.ToString("D"), StringComparison.Ordinal) && c.Value > 0),
                $"{service}: no row of agency {agency:D} after the first seed");
        var empty = counts.Keys.Where(k => k.EndsWith("|" + EmptyAgency, StringComparison.Ordinal)).ToList();
        Assert.True(empty.Count == 0, $"{service}: rows with the empty agency: {string.Join(", ", empty)}");
    }

    private static void AssertSecondRunWroteNothing(string service, SortedDictionary<string, long> first, SortedDictionary<string, long> second)
    {
        var changed = first.Keys.Union(second.Keys)
            .Where(k => first.GetValueOrDefault(k) != second.GetValueOrDefault(k))
            .Select(k => $"{k}: {first.GetValueOrDefault(k)} -> {second.GetValueOrDefault(k)}")
            .ToList();
        Assert.True(changed.Count == 0, $"{service}: the second seed wrote rows:\n" + string.Join('\n', changed));
    }

    /// <summary>The seeder as the service's Program.cs runs it (inside the national tenant where Program.cs enters it), as the app role.</summary>
    private async Task SeedTwiceAsync<TContext>(string name, bool nationalFrame, Func<TContext, Task> seed) where TContext : DbContext
    {
        var (admin, app) = await HardenedAsync<TContext>(name);
        await using var provider = Provider<TContext>(app, asApplication: true);

        async Task RunAsync()
        {
            using var national = nationalFrame ? TenantIdFlow.Enter(TenantDefaults.DefaultTenantId) : null;
            await using var scope = provider.CreateAsyncScope();
            await seed(scope.ServiceProvider.GetRequiredService<TContext>());
        }

        await RunAsync();
        var first = await CountsByAgencyAsync(admin);
        AssertEachAgencyAndNoEmptyAgency(name, first);

        await RunAsync();
        AssertSecondRunWroteNothing(name, first, await CountsByAgencyAsync(admin));
        NpgsqlConnection.ClearAllPools();
    }

    public static TheoryData<string> Services() => new()
    {
        "auth-directory", "payroll", "hr-contracts", "admin-logistics", "hr-movements", "idcard", "it-infra", "records-archive",
        "hr-training", "hr-health", "compliance", "dev-analytics"
    };

    [Trait("Category", "Testcontainers")]
    [SkippableTheory]
    [MemberData(nameof(Services))]
    public async Task A_service_seeds_three_agencies_as_its_application_role_and_a_second_run_writes_nothing(string service)
    {
        Skip.IfNot(RealInfra.IsEnabled);
        // Each as its Program.cs calls it: Auth.Directory, Payroll, HR.Contracts, HR.Health, Compliance and Dev.Analytics set the
        // national tenant around their seed block; the others leave the agencies to the seeder.
        var run = service switch
        {
            "auth-directory" => SeedTwiceAsync<AuthDirectoryDbContext>(service, true, db => AcceptanceAuthSeeder.SeedAsync(db)),
            "payroll" => SeedTwiceAsync<PayrollDbContext>(service, true, db => AcceptancePayrollSeeder.SeedAsync(db)),
            "hr-contracts" => SeedTwiceAsync<ContractsDbContext>(service, true, db => AcceptanceContractsSeeder.SeedAsync(db)),
            "admin-logistics" => SeedTwiceAsync<AdminLogisticsDbContext>(service, false, db => AcceptanceLogisticsSeeder.SeedAsync(db)),
            "hr-movements" => SeedTwiceAsync<MovementsDbContext>(service, false, db => AcceptanceMovementsSeeder.SeedAsync(db)),
            "idcard" => SeedTwiceAsync<IDCardDbContext>(service, false, db => AcceptanceIdCardSeeder.SeedAsync(db)),
            "it-infra" => SeedTwiceAsync<ITInfraDbContext>(service, false, db => AcceptanceITSeeder.SeedAsync(db)),
            "records-archive" => SeedTwiceAsync<ArchiveDbContext>(service, false, db => AcceptanceArchiveSeeder.SeedAsync(db)),
            "hr-training" => SeedTwiceAsync<TrainingDbContext>(service, false, db => AcceptanceTrainingSeeder.SeedAsync(db)),
            "hr-health" => SeedTwiceAsync<HealthDbContext>(service, true, db => AcceptanceHealthSeeder.SeedAsync(db)),
            "compliance" => SeedTwiceAsync<ComplianceDbContext>(service, true, db => AcceptanceComplianceSeeder.SeedAsync(db)),
            "dev-analytics" => SeedTwiceAsync<AnalyticsDbContext>(service, true, db => AcceptanceAnalyticsSeeder.SeedAsync(db)),
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };
        await run;
    }

    private static WebApplicationFactory<HRCoreWebProgram> HrCoreHost(string app) =>
        new WebApplicationFactory<HRCoreWebProgram>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.UseSetting("ConnectionStrings:HRCoreDb", app);
            builder.UseSetting("Seed:Profile", "Acceptance");
            builder.UseSetting("HrGateway:InternalBaseUrl", "http://localhost:5200");
            builder.UseSetting("Integration:FileStorageBaseUrl", "http://localhost:56129");
            builder.UseSetting("Keycloak:Authority", "http://localhost:8080/realms/hrmanagement");
            builder.UseSetting("HrAuth:BehindGateway", "true");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:RunMigrationsAtStartup"] = "false",
                [TenantSession.ThrowOnMissingTenantKey] = "true",
                ["ConnectionStrings:HRCoreDb"] = app,
                ["Seed:Profile"] = "Acceptance",
                ["HrAuth:BehindGateway"] = "true",
                ["Keycloak:Authority"] = "http://localhost:8080/realms/hrmanagement",
                ["HrGateway:InternalBaseUrl"] = "http://localhost:5200",
                ["Integration:FileStorageBaseUrl"] = "http://localhost:56129"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddIntegrationTestAuthentication();
            });
        });

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task HR_Core_starts_twice_on_its_application_role_with_the_national_and_acceptance_packs_and_the_second_start_writes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Pol047Pg.MigratedAsync(fixture, "o69seed");
        var app = await Pol047Pg.ForcedAppAsync(fixture, admin);
        // The bootstrap applies PLAN-48's national read on hr_core_db: an agency's session reads the national grades it copies.
        await Pol047Pg.ApplyNationalSharedReadAsync(admin);

        // A start runs Program.cs to app.Run: the national pack, the acceptance pack and its patches, the reports and the org-unit
        // maintenance, as the application role; a seed failure stops an Acceptance start, so a start that returns is a seed that ran.
        await using (var first = HrCoreHost(app))
            _ = first.Services;
        var afterFirst = await CountsByAgencyAsync(admin);
        AssertEachAgencyAndNoEmptyAgency("hr-core", afterFirst);
        Assert.True(afterFirst.GetValueOrDefault($"OrgUnits|{TenantDefaults.DefaultTenantId:D}") > 0, "hr-core: no national org unit");
        // PLAN-84 (P-12): the demo's reference patch is the Demo profile's only — the national reference of an Acceptance start holds
        // none of G1..G10 (each acceptance agency gets them from the acceptance patch, as before).
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM "ReferenceCatalogEntries" WHERE "TenantId" = '{TenantDefaults.DefaultTenantId:D}' AND "CatalogKind" = 'Grade' AND "Code" IN ('G1','G2','G3','G4','G5','G6','G7','G8','G9','G10')"""));

        await using (var second = HrCoreHost(app))
            _ = second.Services;
        AssertSecondRunWroteNothing("hr-core", afterFirst, await CountsByAgencyAsync(admin));
        NpgsqlConnection.ClearAllPools();
    }
}
