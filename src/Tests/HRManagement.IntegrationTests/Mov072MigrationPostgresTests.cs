using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-72 (P-10): migration MOV072 on data shaped like the demo's, written by SQL of the previous schema, migrated as a
/// non-superuser that owns the tables (as <c>hr_movements_migrator</c> does), under FORCE: the administrator's bootstrap step
/// creates btree_gist first (the migrator may not), then the index and the three constraints are created and no row moves.
/// Without that step the migrator cannot create the extension; with two open transfers of one employee the index refuses —
/// so the count that stops it is known before the server (P0 counted none there).
/// </summary>
[Collection("PostgreSql")]
public sealed class Mov072MigrationPostgresTests(PostgreSqlFixture fixture)
{
    private const string PreviousMigration = "20261209165455_OPS069_KnownTenants";
    private const string Mov072 = "20261214123803_MOV072_OneOpenTransfer";
    private static readonly Guid Tenant = Guid.Parse("a0000072-0000-4000-8000-0000000000d1");

    private static MovementsDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<MovementsDbContext>().UseNpgsql(connection).Options);

    private async Task<(string Admin, string Owner)> PreviousSchemaOwnedByAMigratorAsync()
    {
        var admin = await fixture.CreateDatabaseAsync($"mov072_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = Db(admin))
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var role = $"mov072_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database;
        var login = $"mov072-{Guid.NewGuid():N}";
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD '{login}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
            GRANT CONNECT ON DATABASE "{database}" TO {role};
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            DO $do$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                    EXECUTE format('ALTER TABLE public.%I OWNER TO {role}', t.tablename);
                END LOOP;
                FOR t IN SELECT c.table_name FROM information_schema.columns c
                         JOIN pg_tables p ON p.schemaname = 'public' AND p.tablename = c.table_name
                         WHERE c.table_schema = 'public' AND c.column_name = 'TenantId'
                           AND c.table_name NOT IN ('AuditLogs', 'EntityAuditLogs')
                           AND c.table_name NOT LIKE 'InboxState%' AND c.table_name NOT LIKE 'OutboxState%' AND c.table_name NOT LIKE 'OutboxMessage%' LOOP
                    EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', t.table_name);
                    EXECUTE format('ALTER TABLE public.%I FORCE ROW LEVEL SECURITY', t.table_name);
                END LOOP;
            END
            $do$;
            """);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT has_database_privilege('{role}', '{database}', 'CREATE')"));
        return (admin, new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = login }.ConnectionString);
    }

    /// <summary>The demo's shape (P0): 20 approved transfers of distinct employees, 48 cancelled approved, pending and rejected; secondments and loans in every state, some past their end.</summary>
    private static async Task DemoShapedAsync(string admin)
    {
        var rows = new List<string>();
        var today = DateTime.UtcNow.Date;
        for (var i = 0; i < 88; i++)
        {
            var (status, cancelled) = i switch { < 20 => (1, false), < 68 => (1, true), < 78 => (0, false), _ => (2, false) };
            rows.Add($"""('{Guid.NewGuid()}','{Tenant}','{Guid.NewGuid()}','{Guid.NewGuid()}','{Guid.NewGuid()}','{today.AddDays(-30 - i):yyyy-MM-dd}','{today.AddDays(-10 - i):yyyy-MM-dd}',{status},{(cancelled ? "true" : "false")},now(),now())""");
        }

        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "TransferRequests" ("Id","TenantId","EmployeeId","FromOrgUnitId","ToOrgUnitId","RequestDate","EffectiveDate","Status","IsCancelled","CreatedAt","UpdatedAt")
            VALUES {string.Join(",\n", rows)};
            """);
        foreach (var (table, columns) in new[]
                 {
                     ("SecondmentRequests", "\"HostOrg\""),
                     ("LoanAssignmentRequests", "\"LendingOrgUnitId\",\"BorrowingOrgUnitId\""),
                 })
        {
            var values = new List<string>();
            for (var i = 0; i < 20; i++)
            {
                var start = today.AddDays(-150 + (i * 5));
                var extra = table == "SecondmentRequests" ? "'x'" : $"'{Guid.NewGuid()}','{Guid.NewGuid()}'";
                values.Add($"""('{Guid.NewGuid()}','{Tenant}','{Guid.NewGuid()}',{extra},'{start:yyyy-MM-dd}','{start.AddDays(60):yyyy-MM-dd}',{i % 4},false,now(),now())""");
            }

            await Pol047Pg.ExecAsync(admin, $"""
                INSERT INTO "{table}" ("Id","TenantId","EmployeeId",{columns},"StartDate","EndDate","Status","IsCancelled","CreatedAt","UpdatedAt")
                VALUES {string.Join(",\n", values)};
                """);
        }
    }

    private static Task<string> FingerprintAsync(string admin) => Pol047Pg.ScalarAsync<string>(admin, """
        SELECT md5(coalesce((SELECT string_agg("Id"::text || '|' || "Status" || '|' || "IsCancelled", ';' ORDER BY "Id") FROM "TransferRequests"), '')
                || coalesce((SELECT string_agg("Id"::text || '|' || "Status" || '|' || "EndDate", ';' ORDER BY "Id") FROM "SecondmentRequests"), '')
                || coalesce((SELECT string_agg("Id"::text || '|' || "Status" || '|' || "EndDate", ';' ORDER BY "Id") FROM "LoanAssignmentRequests"), ''))
        """);

    private static async Task BootstrapExtensionsAsync(string admin)
    {
        var sql = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "deploy", "bootstrap", "ensure-extensions.sql"));
        await Pol047Pg.ExecAsync(admin, sql);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_migrator_creates_the_index_and_the_constraints_on_demo_shaped_data_after_the_bootstraps_extension_step()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PreviousSchemaOwnedByAMigratorAsync();
        await DemoShapedAsync(admin);
        var before = await FingerprintAsync(admin);

        // Without the administrator's step the migrator may not create btree_gist: why bootstrap.sh step 3 creates it.
        await using (var migrator = Db(owner))
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.GetService<IMigrator>().MigrateAsync(Mov072));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        await BootstrapExtensionsAsync(admin);
        await using (var migrator = Db(owner))
            await migrator.GetService<IMigrator>().MigrateAsync(Mov072);

        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"""SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = '{MovementConstraints.OneOpenTransfer}' AND indexdef LIKE '%UNIQUE%')"""));
        foreach (var name in new[] { MovementConstraints.SecondmentPeriods, MovementConstraints.LoanPeriods, MovementConstraints.DelegationPeriods })
            Assert.Equal("x", await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT contype::text FROM pg_constraint WHERE conname = '{name}'"""));
        Assert.Equal(before, await FingerprintAsync(admin));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{Mov072}'"""));

        // A second run changes nothing; the down migration takes them away again.
        await using (var migrator = Db(owner))
            await migrator.GetService<IMigrator>().MigrateAsync(Mov072);
        await using (var migrator = Db(owner))
            await migrator.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM pg_constraint WHERE conname LIKE 'EX\_%OpenPeriodPerEmployee'"""));
        Assert.Equal(before, await FingerprintAsync(admin));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_open_transfers_of_one_employee_stop_the_migration_and_change_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PreviousSchemaOwnedByAMigratorAsync();
        var employee = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "TransferRequests" ("Id","TenantId","EmployeeId","FromOrgUnitId","ToOrgUnitId","RequestDate","EffectiveDate","Status","IsCancelled","CreatedAt","UpdatedAt")
            VALUES ('{Guid.NewGuid()}','{Tenant}','{employee}','{Guid.NewGuid()}','{Guid.NewGuid()}','2026-10-01','2026-11-01',1,false,now(),now()),
                   ('{Guid.NewGuid()}','{Tenant}','{employee}','{Guid.NewGuid()}','{Guid.NewGuid()}','2026-10-02','2026-11-02',1,false,now(),now());
            """);
        await BootstrapExtensionsAsync(admin);

        await using var migrator = Db(owner);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.GetService<IMigrator>().MigrateAsync(Mov072));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{Mov072}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM pg_indexes WHERE indexname = '{MovementConstraints.OneOpenTransfer}'"""));
    }
}
