using Admin.Logistics.Infrastructure.Data;
using Auth.Directory.Infrastructure.Data;
using Compliance.Infrastructure.Data;
using Dev.Analytics.Infrastructure.Data;
using File.Storage.Infrastructure.Data;
using HR.Contracts.Infrastructure.Data;
using HR.Core.Infrastructure.Data;
using HR.Health.Infrastructure.Data;
using HR.Movements.Infrastructure.Data;
using HR.Training.Infrastructure.Data;
using HRManagement.Gateway.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using IDCard.Infrastructure.Data;
using IT.Infra.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Payroll.Infrastructure.Data;
using Records.Archive.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-10) on PostgreSQL: every database migrated as its owner and hardened as the bootstrap hardens it (TEN-002C, and for
/// hr_core_db PLAN-48's national read and the careers read): every tenant table is under ENABLE and FORCE with tenant_isolation's
/// USING and WITH CHECK (apart from TEN-002C's named exclusions), and every policy is one of the named ones — tenant_isolation,
/// and the two SELECT-only permissive reads national_shared_read and careers_public_read. A planted extra permissive policy is
/// found by table and name.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069PolicyInventoryPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly HashSet<string> NamedReads = new(StringComparer.Ordinal)
    {
        TenantRlsMigrationHelper.NationalSharedReadPolicyName,
        TenantRlsMigrationHelper.PublicCareersReadPolicyName
    };

    private static ServiceProvider Owner<TContext>(string connection) where TContext : DbContext
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddDbContext<TContext>(o => o.UseNpgsql(connection, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name)));
        return services.BuildServiceProvider();
    }

    private async Task<string> MigratedAndHardenedAsync<TContext>(string name, bool hrCore = false) where TContext : DbContext
    {
        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69pol_" + name + "_", 50));
        await using (var owner = Owner<TContext>(admin))
        await using (var scope = owner.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync();
        _ = await Pol047Pg.ForcedAppAsync(fixture, admin);
        if (hrCore)
            await Pol047Pg.ApplyNationalSharedReadAsync(admin);
        return admin;
    }

    /// <summary>The problems of one database: an unnamed policy, a named read that writes, a tenant table not forced with both clauses.</summary>
    public static async Task<List<string>> ProblemsAsync(string connection, string database)
    {
        var problems = new List<string>();
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using (var policies = new NpgsqlCommand(
            "SELECT tablename, policyname, permissive, cmd, (qual IS NOT NULL), (with_check IS NOT NULL) FROM pg_policies WHERE schemaname = 'public' ORDER BY 1, 2",
            conn))
        await using (var reader = await policies.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var (table, name, permissive, cmd, hasQual, hasCheck) =
                    (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.GetBoolean(5));
                if (name == "tenant_isolation")
                {
                    if (!hasQual || !hasCheck || cmd != "ALL")
                        problems.Add($"{database}.{table}: tenant_isolation without both clauses (cmd={cmd})");
                }
                else if (!NamedReads.Contains(name))
                {
                    problems.Add($"{database}.{table}: unnamed policy {name} ({permissive} {cmd})");
                }
                else if (permissive != "PERMISSIVE" || cmd != "SELECT" || hasCheck)
                {
                    problems.Add($"{database}.{table}: {name} is not a PERMISSIVE SELECT-only policy ({permissive} {cmd})");
                }
            }
        }

        var excluded = string.Join(", ", TenantRlsExclusions.Tables.Select(t => $"'{t}'"));
        var prefixes = string.Join(" ", TenantRlsExclusions.TablePrefixes.Select(p => $"AND c.relname NOT LIKE '{p}%'"));
        await using (var tables = new NpgsqlCommand(
            $"""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'tenant_isolation' AND p.polwithcheck IS NOT NULL)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'TenantId' AND a.attnum > 0 AND NOT a.attisdropped
            WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname NOT IN ({excluded}) {prefixes}
            ORDER BY 1
            """, conn))
        await using (var reader = await tables.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                if (!reader.GetBoolean(1) || !reader.GetBoolean(2) || !reader.GetBoolean(3))
                    problems.Add($"{database}.{reader.GetString(0)}: enabled={reader.GetBoolean(1)} forced={reader.GetBoolean(2)} withCheck={reader.GetBoolean(3)}");
            }
        }

        return problems;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Every_tenant_table_is_forced_with_both_clauses_and_every_policy_is_a_named_one()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var databases = new List<(string Name, string Admin)>
        {
            ("hr_core", await MigratedAndHardenedAsync<HRCoreDbContext>("core", hrCore: true)),
            ("payroll", await MigratedAndHardenedAsync<PayrollDbContext>("pay")),
            ("contracts", await MigratedAndHardenedAsync<ContractsDbContext>("con")),
            ("health", await MigratedAndHardenedAsync<HealthDbContext>("hea")),
            ("movements", await MigratedAndHardenedAsync<MovementsDbContext>("mov")),
            ("training", await MigratedAndHardenedAsync<TrainingDbContext>("tra")),
            ("idcard", await MigratedAndHardenedAsync<IDCardDbContext>("idc")),
            ("archive", await MigratedAndHardenedAsync<ArchiveDbContext>("arc")),
            ("admin", await MigratedAndHardenedAsync<AdminLogisticsDbContext>("adm")),
            ("it_infra", await MigratedAndHardenedAsync<ITInfraDbContext>("itf")),
            ("analytics", await MigratedAndHardenedAsync<AnalyticsDbContext>("ana")),
            ("compliance", await MigratedAndHardenedAsync<ComplianceDbContext>("cmp")),
            ("auth_directory", await MigratedAndHardenedAsync<AuthDirectoryDbContext>("aut")),
            ("file_storage", await MigratedAndHardenedAsync<FileStorageDbContext>("fil")),
            ("gateway_audit", await MigratedAndHardenedAsync<GatewayAuditDbContext>("gwa"))
        };

        var problems = new List<string>();
        foreach (var (name, admin) in databases)
            problems.AddRange(await ProblemsAsync(admin, name));
        Assert.True(problems.Count == 0, "PLAN-69 (P-10) policies:\n" + string.Join('\n', problems));

        // The careers read is on hr_core_db's seven tables and nowhere else; the national read on its ten.
        Assert.Empty(await Pol047PgRowsAsync(databases[0].Admin, TenantRlsMigrationHelper.VerifyPublicCareersReadSql));
        Assert.Empty(await Pol047PgRowsAsync(databases[0].Admin, TenantRlsMigrationHelper.VerifyNationalSharedReadSql));

        // Negative: a planted extra permissive policy is reported by table and name.
        var payroll = databases[1].Admin;
        await Pol047Pg.ExecAsync(payroll, """CREATE POLICY ops069_planted_read ON "PayrollRuns" AS PERMISSIVE FOR SELECT USING (true)""");
        var planted = await ProblemsAsync(payroll, "payroll");
        Assert.Equal(["payroll.PayrollRuns: unnamed policy ops069_planted_read (PERMISSIVE SELECT)"], planted);
        NpgsqlConnection.ClearAllPools();
    }

    private static async Task MigrateAsAStartupHostAsync<TContext>(PostgreSqlFixture postgres, string name) where TContext : DbContext
    {
        var admin = await postgres.CreateDatabaseAsync(TestDatabaseNames.Unique("o69mig_" + name + "_", 50));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddDbContext<TContext>((sp, o) => o
            .UseNpgsql(admin, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name))
            .AddInterceptors(new NpgsqlTenantSessionInterceptor(sp.GetRequiredService<ITenantContext>(), throwOnMissingTenant: true, logger: null)));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync();
    }

    /// <summary>
    /// PLAN-69 (the E2E stack, CI run 48509526722): a host that migrates at start-up does so through its own context, which carries
    /// the per-command interceptor; with <c>Database:Rls:ThrowOnMissingTenant=true</c> and no agency, a migration's data step on a
    /// tenant table was refused, EF rolled the whole batch back, and the seeds met missing tables. A migration's commands are the
    /// owner's work: every context migrates a fresh database that way. Negative: an ordinary query on a tenant table, with no
    /// agency, is still refused by name.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Every_context_migrates_at_start_up_through_the_interceptor_with_the_throw_on_and_no_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        TenantIdFlow.Set(null);
        await MigrateAsAStartupHostAsync<HRCoreDbContext>(fixture, "core");
        await MigrateAsAStartupHostAsync<PayrollDbContext>(fixture, "pay");
        await MigrateAsAStartupHostAsync<ContractsDbContext>(fixture, "con");
        await MigrateAsAStartupHostAsync<HealthDbContext>(fixture, "hea");
        await MigrateAsAStartupHostAsync<MovementsDbContext>(fixture, "mov");
        await MigrateAsAStartupHostAsync<TrainingDbContext>(fixture, "tra");
        await MigrateAsAStartupHostAsync<IDCardDbContext>(fixture, "idc");
        await MigrateAsAStartupHostAsync<ArchiveDbContext>(fixture, "arc");
        await MigrateAsAStartupHostAsync<AdminLogisticsDbContext>(fixture, "adm");
        await MigrateAsAStartupHostAsync<ITInfraDbContext>(fixture, "itf");
        await MigrateAsAStartupHostAsync<AnalyticsDbContext>(fixture, "ana");
        await MigrateAsAStartupHostAsync<ComplianceDbContext>(fixture, "cmp");
        await MigrateAsAStartupHostAsync<AuthDirectoryDbContext>(fixture, "aut");
        await MigrateAsAStartupHostAsync<FileStorageDbContext>(fixture, "fil");
        await MigrateAsAStartupHostAsync<GatewayAuditDbContext>(fixture, "gwa");

        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69mig_neg_", 50));
        await using (var owner = Owner<PayrollDbContext>(admin))
        await using (var scope = owner.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PayrollDbContext>().Database.MigrateAsync();
        var options = new DbContextOptionsBuilder<PayrollDbContext>()
            .UseNpgsql(admin)
            .AddInterceptors(new NpgsqlTenantSessionInterceptor(new TenantContext(new Microsoft.AspNetCore.Http.HttpContextAccessor()), throwOnMissingTenant: true, logger: null))
            .Options;
        await using var strict = new PayrollDbContext(options);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => strict.PayrollRuns.CountAsync());
        Assert.Contains("\"PayrollRuns\"", refused.Message, StringComparison.Ordinal);
        NpgsqlConnection.ClearAllPools();
    }

    private static async Task<List<string>> Pol047PgRowsAsync(string connection, string sql)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0));
        return rows;
    }
}
