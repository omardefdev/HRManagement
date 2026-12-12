using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Migrations;
using HRManagement.SharedKernel.Employment;
using HRManagement.TestSupport.Policy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (P-4, P-12): <c>LVA071_BalanceLedger</c> as a server runs it — on the previous schema, owned by a NOSUPERUSER NOBYPASSRLS role
/// (as production's <c>hr_contracts_migrator</c>), with forced row security on every tenant table, in two agencies, on balances shaped like
/// the demo's (an annual entitlement of 30, used days between 0 and 15, no line). After it every balance has its <c>Opening</c> line and,
/// when it has used days, one <c>Debit</c> line, in its own agency; every balance equals its lines; FORCE is back; a second run adds
/// nothing. The rest of the schema sets the previous policies' balance flag and limits (Annual from a balance, no carry-over). Then the
/// application, as its own role, approves and cancels a leave on a migrated balance, and runs the year-opening job on the migrated agencies
/// (the migrated balances untouched, the next year opened, a hire's first year in proportion, a second pass makes nothing); every balance
/// still equals its lines.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071LedgerMigrationPostgresTests(PostgreSqlFixture fixture)
{
    private const string PreviousMigration = "20261209165430_OPS069_KnownTenants";

    private static ContractsDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options);

    private async Task<(string Admin, string Owner)> PreviousSchemaOwnedByAMigratorAsync()
    {
        var admin = await fixture.CreateDatabaseAsync($"lva071_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = Db(admin))
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var role = $"lva071_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database;
        var login = $"lva071-{Guid.NewGuid():N}";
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
                -- TEN-002C's set: every tenant table, without the global ones it names (the audit log among them) and the bus's tables.
                FOR t IN SELECT c.table_name FROM information_schema.columns c
                         JOIN pg_tables p ON p.schemaname = 'public' AND p.tablename = c.table_name
                         WHERE c.table_schema = 'public' AND c.column_name = 'TenantId'
                           AND c.table_name NOT IN ('Tenants', 'TenantAssignmentRules', 'TenantQuarantineEntries', 'SodRules', 'ConflictingRolePairs', 'AuditLogs', 'EntityAuditLogs')
                           AND c.table_name NOT LIKE 'InboxState%' AND c.table_name NOT LIKE 'OutboxState%' AND c.table_name NOT LIKE 'OutboxMessage%' LOOP
                    EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', t.table_name);
                    EXECUTE format('ALTER TABLE public.%I FORCE ROW LEVEL SECURITY', t.table_name);
                END LOOP;
            END
            $do$;
            """);
        return (admin, new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = login }.ConnectionString);
    }

    /// <summary>A balance written by SQL of the previous schema (its own columns; no ledger existed), as the seed wrote the demo's.</summary>
    private static async Task<Guid> OlderBalanceAsync(string admin, Guid tenant, Guid employee, int year, int entitlement, int used)
    {
        var id = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "LeaveBalances" ("Id","TenantId","EmployeeId","LeaveType","Year","TotalEntitlement","Used","CreatedAt","UpdatedAt")
            VALUES ('{id}','{tenant}','{employee}','Annual',{year},{entitlement},{used},now(),now());
            """);
        return id;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_migration_writes_each_balances_opening_and_used_days_as_lines_as_a_non_superuser_owner_and_a_second_run_adds_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PreviousSchemaOwnedByAMigratorAsync();

        // Shaped like the demo: 30 days each, used 0..15 (one with none), in two agencies.
        var rows = new List<(Guid Id, Guid Tenant, int Used)>();
        var used = new[] { 0, 3, 15, 7, 12 };
        foreach (var (tenant, i) in new[] { Lva071Pg.TenantA, Lva071Pg.TenantA, Lva071Pg.TenantA, Lva071Pg.TenantB, Lva071Pg.TenantB }.Select((t, i) => (t, i)))
            rows.Add((await OlderBalanceAsync(admin, tenant, Guid.NewGuid(), 2026, 30, used[i]), tenant, used[i]));
        // And each agency's policies as the previous schema held them (no balance flag, no limit per request, no carry-over).
        foreach (var tenant in new[] { Lva071Pg.TenantA, Lva071Pg.TenantB })
            await Pol047Pg.ExecAsync(admin, $"""
                INSERT INTO "LeavePolicies" ("Id","TenantId","LeaveType","MaxDaysPerYear","RequiresMedicalCertificate","IsPaid","MinNoticeDays","CreatedAt","UpdatedAt")
                VALUES ('{Guid.NewGuid()}','{tenant}','Annual',30,false,true,0,now(),now()), ('{Guid.NewGuid()}','{tenant}','Sick',15,true,true,0,now(),now());
                """);
        var before = await Pol047Pg.ScalarAsync<string>(admin, """SELECT md5(string_agg("Id"::text || '|' || "TotalEntitlement" || '|' || "Used", ';' ORDER BY "Id")) FROM "LeaveBalances" """);

        // The control: the owner sees no balance under FORCE, so an insert reading them would have written nothing.
        Assert.False(await Pol047Pg.ScalarAsync<bool>(owner, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "LeaveBalances" """));

        await using (var migrator = Db(owner))
            await migrator.GetService<IMigrator>().MigrateAsync("20261212063832_LVA071_BalanceLedger");

        // One opening line per balance, one debit line per balance with used days: 5 + 4.
        Assert.Equal(9L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "LeaveBalanceEntries" """));
        foreach (var (id, tenant, days) in rows)
        {
            Assert.Equal($"Opening|Entitlement|30|Migration|{LVA071_BalanceLedger.SourceRef}|{tenant}", await Pol047Pg.ScalarAsync<string>(admin,
                $"""SELECT "Kind" || '|' || "Side" || '|' || "Days" || '|' || "Source" || '|' || "SourceRef" || '|' || "TenantId" FROM "LeaveBalanceEntries" WHERE "LeaveBalanceId" = '{id}' AND "Kind" = 'Opening'"""));
            Assert.Equal(days == 0 ? 0L : 1L, await Pol047Pg.ScalarAsync<long>(admin,
                $"""SELECT count(*) FROM "LeaveBalanceEntries" WHERE "LeaveBalanceId" = '{id}' AND "Kind" = 'Debit' AND "Side" = 'Used' AND "Days" = {days} AND "TenantId" = '{tenant}'"""));
        }

        // Every balance equals its lines; no balance changed.
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, """
            SELECT count(*) FROM "LeaveBalances" b
            WHERE b."TotalEntitlement" <> coalesce((SELECT sum("Days") FROM "LeaveBalanceEntries" e WHERE e."LeaveBalanceId" = b."Id" AND e."Side" = 'Entitlement'), 0)
               OR b."Used" <> coalesce((SELECT sum("Days") FROM "LeaveBalanceEntries" e WHERE e."LeaveBalanceId" = b."Id" AND e."Side" = 'Used'), 0)
            """));
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, """SELECT md5(string_agg("Id"::text || '|' || "TotalEntitlement" || '|' || "Used", ';' ORDER BY "Id")) FROM "LeaveBalances" """));

        // FORCE is back on both tables, the new table has the tenant policy, and each agency reads only its own lines.
        foreach (var table in new[] { "LeaveBalances", "LeaveBalanceEntries" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"""SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE relname = '{table}'"""), table);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin,
            """SELECT count(*) FROM pg_policies WHERE tablename = 'LeaveBalanceEntries' AND policyname = 'tenant_isolation' AND qual IS NOT NULL AND with_check IS NOT NULL"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "LeaveBalanceEntries" """));
        Assert.Equal(5L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "LeaveBalanceEntries" """, Lva071Pg.TenantA));
        Assert.Equal(4L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "LeaveBalanceEntries" """, Lva071Pg.TenantB));

        // A second run of the data step (a migration retried after a failure) adds nothing.
        await Pol047Pg.ExecAsync(owner, LVA071_BalanceLedger.Backfill);
        Assert.Equal(9L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "LeaveBalanceEntries" """));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE relname = 'LeaveBalanceEntries'"""));

        // The rest of the schema, then the application as its own role: an approval and a cancellation on a migrated balance (used 3).
        await using (var migrator = Db(owner))
            await migrator.Database.MigrateAsync();
        // The policies' step, under FORCE as the same owner: Annual counts from a balance, Sick is measured by its limits; no carry-over.
        Assert.Equal("Annual|t|30|-;Annual|t|30|-;Sick|f|15|-;Sick|f|15|-", await Pol047Pg.ScalarAsync<string>(admin,
            """SELECT string_agg("LeaveType" || '|' || "UsesBalance"::text::char || '|' || coalesce("MaxDaysPerRequest"::text, '-') || '|' || coalesce("CarryOverMaxDays"::text, '-'), ';' ORDER BY "LeaveType") FROM "LeavePolicies" """));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        await using var provider = Lva071Pg.AppProvider(app);
        var migrated = rows[1];
        var employee = Guid.Parse(await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "EmployeeId"::text FROM "LeaveBalances" WHERE "Id" = '{migrated.Id}'"""));
        var sunday = new DateOnly(2026, 12, 20);
        var (leave, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, sunday, sunday.AddDays(2)));
        var approver = Guid.NewGuid();
        var approved = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            new ApproveLeaveRequestHandler(sp.GetRequiredService<IContractsRepository>(), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
                .Handle(new ApproveLeaveRequestCommand(leave, approver), CancellationToken.None));
        Assert.True(approved.Success, approved.Error);
        Assert.Equal(6, await Pol047Pg.ScalarAsync<int>(admin, $"""SELECT "Used" FROM "LeaveBalances" WHERE "Id" = '{migrated.Id}'"""));
        var cancelled = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            new CancelLeaveRequestHandler(sp.GetRequiredService<IContractsRepository>(), Mock.Of<IEventPublisher>())
                .Handle(new CancelLeaveRequestCommand(leave, approver), CancellationToken.None));
        Assert.True(cancelled.Success, cancelled.Error);
        Assert.Equal(3, await Pol047Pg.ScalarAsync<int>(admin, $"""SELECT "Used" FROM "LeaveBalances" WHERE "Id" = '{migrated.Id}'"""));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantB, CancellationToken.None)));

        // The year-opening job on the migrated agencies (15 December 2026 in Damascus: 2026 and 2027 open). The five migrated employees
        // (in service since 2015) keep their 2026 balances as they were and get 2027's from the migrated policy; a hire of 1 July 2026 gets
        // 2026's in proportion (30 × 184 ÷ 365 = 15) and 2027's whole. A second pass makes nothing; every balance still equals its lines.
        var directory = new Lva071YearOpeningPostgresTests.FakeDirectory();
        var hire = Guid.NewGuid();
        var since2015 = new List<(Guid Employee, Guid Tenant)>();
        foreach (var row in rows)
            since2015.Add((Guid.Parse(await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "EmployeeId"::text FROM "LeaveBalances" WHERE "Id" = '{row.Id}'""")), row.Tenant));
        foreach (var tenant in new[] { Lva071Pg.TenantA, Lva071Pg.TenantB })
            directory.ByTenant[tenant] = since2015.Where(x => x.Tenant == tenant).Select(x => new InServiceEmployee(x.Employee, new DateOnly(2015, 1, 1), "Active")).ToList();
        directory.ByTenant[Lva071Pg.TenantA].Add(new InServiceEmployee(hire, new DateOnly(2026, 7, 1), "Active"));
        var migratedBefore = await Pol047Pg.ScalarAsync<string>(admin,
            """SELECT md5(string_agg("Id"::text || '|' || "TotalEntitlement" || '|' || "Used", ';' ORDER BY "Id")) FROM "LeaveBalances" """);
        await using (var opening = Lva071YearOpeningPostgresTests.Provider(app, directory))
        {
            var first = await Lva071YearOpeningPostgresTests.PassAsync(opening);
            Assert.Empty(first.Failed);
            Assert.Equal(migratedBefore, await Pol047Pg.ScalarAsync<string>(admin,
                $"""SELECT md5(string_agg("Id"::text || '|' || "TotalEntitlement" || '|' || "Used", ';' ORDER BY "Id")) FROM "LeaveBalances" WHERE "Year" = 2026 AND "EmployeeId" <> '{hire}'"""));
            Assert.Equal("2026|15|2026-07-01;2027|30|-", await Pol047Pg.ScalarAsync<string>(admin,
                $"""SELECT string_agg("Year" || '|' || "TotalEntitlement" || '|' || coalesce("EntitlementFrom"::text, '-'), ';' ORDER BY "Year") FROM "LeaveBalances" WHERE "EmployeeId" = '{hire}'"""));
            Assert.Equal(5L, await Pol047Pg.ScalarAsync<long>(admin,
                """SELECT count(*) FROM "LeaveBalances" WHERE "Year" = 2027 AND "TotalEntitlement" = 30 AND "LeaveType" = 'Annual' AND "EntitlementFrom" IS NULL AND "EmployeeId" IN (SELECT "EmployeeId" FROM "LeaveBalances" WHERE "Year" = 2026 AND "EntitlementFrom" IS NULL)"""));
            var lines = await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "LeaveBalanceEntries" """);
            var second = await Lva071YearOpeningPostgresTests.PassAsync(opening);
            Assert.Empty(second.Failed);
            Assert.Equal(lines, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "LeaveBalanceEntries" """));
            foreach (var tenant in new[] { Lva071Pg.TenantA, Lva071Pg.TenantB })
                Assert.Equal(0, await Lva071Pg.AsTenantAsync(opening, tenant, sp =>
                    LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), tenant, CancellationToken.None)));
        }
    }

    /// <summary>
    /// PLAN-71 (P-10, P-15): after a rollback, the older images approve a leave by moving the balance's used days with no line (written here
    /// by the superuser as those images wrote it). The reconciliation counts the balance; the integrity report lists the request (no Debit
    /// line); a repair recorded by one person and approved by another writes only its Debit line — the used days already hold the request —
    /// and the balance equals its lines again.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_leave_approved_by_the_older_images_after_a_rollback_is_shown_and_repaired_by_two_people()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "rollback");
        var app = await Lva071Pg.ForcedAppAsync(fixture, admin);
        var services = Lva071Pg.AppServices(app);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<HRManagement.ServiceDefaults.CodeGeneration.ICodeGenerationClient>(new HRManagement.TestSupport.CodeGeneration.FakeCodeGenerationClient());
        services.AddScoped<LeaveIntegrityService>();
        await using var provider = services.BuildServiceProvider();
        var employee = Guid.NewGuid();
        var sunday = new DateOnly(2027, 3, 7);
        var (balanceId, leaveId) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new HR.Contracts.Domain.Entities.LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
            var balance = await LeaveBalanceLedger.CreateAsync(sp.GetRequiredService<IContractsRepository>(), new LeaveBalanceOpening(employee, LeaveType.Annual, 2027, 30),
                LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "run"), CancellationToken.None);
            await db.SaveChangesAsync();
            var (leave, _) = await Lva071Pg.PendingLeaveAsync(sp, employee, sunday, sunday.AddDays(2));
            return (balance.Id, leave);
        });

        // The older images' approval: the request approved, its transaction completed, the used days moved — and no line.
        await Pol047Pg.ExecAsync(admin, $"""
            UPDATE "LeaveRequests" SET "Status" = 'Approved' WHERE "Id" = '{leaveId}';
            UPDATE "ServiceTransactions" SET "State" = 'Completed' WHERE "Id" = (SELECT "ServiceTransactionId" FROM "LeaveRequests" WHERE "Id" = '{leaveId}');
            UPDATE "LeaveBalances" SET "Used" = "Used" + 3 WHERE "Id" = '{balanceId}';
            """);

        Assert.Equal(1, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
        var report = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveIntegrityService>().ReportAsync(null, 1, 50, CancellationToken.None));
        Assert.Equal([LeaveIntegrityKind.NoDebitLine], Assert.Single(report.Items).Kinds);

        var maker = Guid.NewGuid();
        var (repair, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveIntegrityService>()
            .RecordAsync(leaveId, LeaveIntegrityKind.NoDebitLine, "اعتُمد بالإصدار السابق بعد التراجع", maker, CancellationToken.None));
        Assert.Equal((true, (string?)null), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveIntegrityService>()
            .ApproveAsync(repair!.Value, Guid.NewGuid(), CancellationToken.None)));

        Assert.Equal(3, await Pol047Pg.ScalarAsync<int>(admin, $"""SELECT "Used" FROM "LeaveBalances" WHERE "Id" = '{balanceId}'"""));
        Assert.Equal("Debit|Repair|3", await Pol047Pg.ScalarAsync<string>(admin,
            $"""SELECT "Kind" || '|' || "Source" || '|' || "Days" FROM "LeaveBalanceEntries" WHERE "LeaveBalanceId" = '{balanceId}' AND "Kind" = 'Debit'"""));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
        Assert.Equal(0, (await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveIntegrityService>().ReportAsync(null, 1, 50, CancellationToken.None))).Total);
    }
}
