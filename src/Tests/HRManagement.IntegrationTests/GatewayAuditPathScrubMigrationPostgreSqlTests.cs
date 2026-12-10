using HRManagement.Gateway.Data;
using HRManagement.Gateway.Data.Migrations;
using HRManagement.Gateway.Models;
using HRManagement.Gateway.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-68 (§3, D-68-3, P-6): <c>PLAN68_RedactLinkTokensInAuditPaths</c> as a server runs it — on UX067's schema (the migration
/// before it), the tables owned by a NOSUPERUSER NOBYPASSRLS role (as <c>gateway_audit_migrator</c>), both under forced row security
/// (TEN-002C). Rows planted by SQL of that schema, sealed in one chain as the gateway seals them. After the migration, run as that
/// role: the link rows hold <c>[redacted]</c> and no token, every other row is as it was, the security event's resource is redacted,
/// FORCE is back, the chain verifies again from its first row, and a second run changes nothing.
/// </summary>
[Collection("PostgreSql")]
public sealed class GatewayAuditPathScrubMigrationPostgreSqlTests(PostgreSqlFixture fixture)
{
    private const string Previous = "20261113170228_UX067_UserNameRegistry";
    private const string LinkValue = "PlantedLinkValue68.Sig_A";

    private static readonly Guid Agency = Guid.Parse("a0000068-0000-4000-8000-0000000000a1");

    private static GatewayAuditDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<GatewayAuditDbContext>().UseNpgsql(connection).Options);

    [Fact]
    [Trait("Category", "Testcontainers")]
    public async Task The_old_link_paths_are_redacted_as_the_migrator_and_the_chain_still_verifies()
    {
        var admin = await fixture.CreateDatabaseAsync($"plan68_{Guid.NewGuid():N}"[..30]);
        await using (var db = Db(admin))
            await db.GetService<IMigrator>().MigrateAsync(Previous);

        var paths = new[]
        {
            "/api/hr-core/api/employees",
            "/api/files/links/" + LinkValue,
            "/ui/hr-core/Employees",
            "/API/FILES/LINKS/" + LinkValue + "/",
            "/api/files/links%2F" + LinkValue,
            "/api/files/linksets/keep-this",
            "/api/files/links/",
            "/api%2Ffiles%2Flinks%2F" + LinkValue,
        };
        var start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var prev = AuditHashChain.GenesisPrevHash;
        for (var i = 0; i < paths.Length; i++)
        {
            var row = new GatewayAuditEntry
            {
                OccurredAtUtc = start.AddSeconds(i).AddTicks(1234560),
                SequenceNumber = i + 1,
                ChainKey = AuditHashChain.DefaultChainKey,
                CorrelationId = $"corr-68-{i}",
                UserSub = "sub-68",
                Method = "GET",
                Path = paths[i],
                QueryString = i == 1 ? "?download=1" : "",
                StatusCode = i == 3 ? 403 : 200,
                ElapsedMs = 10 + i,
                Decision = i == 3 ? "forbidden" : "allowed",
                ClientIp = "10.0.0.8",
                TenantId = i % 2 == 0 ? Agency : null,
                Reason = i == 3 ? "org-scope-denied" : null
            };
            AuditHashChain.Seal(row, prev);
            prev = row.EventHash!;
            await Pol047Pg.ExecAsync(admin, $"""
                INSERT INTO gateway_audit_entries
                    ("OccurredAtUtc","SequenceNumber","ChainKey","CorrelationId","UserSub","UserName","Method","Path","QueryString","StatusCode",
                     "ElapsedMs","Decision","ClientIp","UserAgent","TenantId","ScopeOrgUnitId","Reason","ResourceType","ResourceId","PrevHash","EventHash")
                VALUES ('{row.OccurredAtUtc.UtcDateTime:yyyy-MM-dd HH:mm:ss.ffffff}+00', {row.SequenceNumber}, '{row.ChainKey}', '{row.CorrelationId}',
                        '{row.UserSub}', NULL, '{row.Method}', '{row.Path}', '{row.QueryString}', {row.StatusCode}, {row.ElapsedMs}, '{row.Decision}',
                        '{row.ClientIp}', NULL, {(row.TenantId is Guid t ? $"'{t}'" : "NULL")}, NULL, {(row.Reason is null ? "NULL" : $"'{row.Reason}'")},
                        NULL, NULL, '{row.PrevHash}', '{row.EventHash}');
                """);
        }
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO security_audit_events ("OccurredAtUtc","EventType","ActorSub","CorrelationId","Resource","DetailJson","TenantId")
            VALUES (now(), 'PrivilegedGateway', 'sub-68', 'corr-68-3', '/API/FILES/LINKS/{LinkValue}/', '{"{"}"status":403{"}"}', NULL),
                   (now(), 'BulkExport', 'sub-68', 'corr-68-9', '/ui/payroll/Export', '{"{"}"status":200{"}"}', '{Agency}');
            """);
        Assert.True(Verifies(await RowsAsync(admin)), "the planted chain does not verify before the migration");

        var owner = await OwnedByAMigratorUnderForceAsync(admin);
        // The migrator sees no row under FORCE: what it changes, it changes only because the migration lifts FORCE.
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, "SELECT count(*) FROM gateway_audit_entries"));

        await using (var db = Db(owner))
            await db.GetService<IMigrator>().MigrateAsync();

        var rows = await RowsAsync(admin);
        Assert.Equal(paths.Length, rows.Count);
        Assert.Equal(
            [
                "/api/hr-core/api/employees",
                "/api/files/links/[redacted]",
                "/ui/hr-core/Employees",
                "/API/FILES/LINKS/[redacted]/",
                "/api/files/links%2F[redacted]",
                "/api/files/linksets/keep-this",
                "/api/files/links/",
                "/api%2Ffiles%2Flinks%2F[redacted]",
            ],
            rows.Select(r => r.Path));
        Assert.All(rows, r => Assert.DoesNotContain(LinkValue, r.Path, StringComparison.Ordinal));
        Assert.Equal("?download=1", rows[1].QueryString);
        Assert.True(Verifies(rows), "the chain does not verify after the migration");
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, "SELECT relforcerowsecurity FROM pg_class WHERE oid = 'gateway_audit_entries'::regclass"));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, "SELECT relforcerowsecurity FROM pg_class WHERE oid = 'security_audit_events'::regclass"));
        Assert.Equal("/API/FILES/LINKS/[redacted]/|/ui/payroll/Export",
            await Pol047Pg.ScalarAsync<string>(admin, "SELECT string_agg(\"Resource\", '|' ORDER BY \"Id\") FROM security_audit_events"));

        // Once: the same SQL again, as the migrator, changes nothing.
        var before = string.Join('|', rows.Select(r => r.Path + ":" + r.EventHash));
        await Pol047Pg.ExecAsync(owner, PLAN68_RedactLinkTokensInAuditPaths.Sql);
        Assert.Equal(before, string.Join('|', (await RowsAsync(admin)).Select(r => r.Path + ":" + r.EventHash)));
    }

    private static async Task<List<GatewayAuditEntry>> RowsAsync(string connection)
    {
        await using var db = Db(connection);
        // The columns of the schema this test plants (PLAN-68's): a later plan's column (PLAN-69's WithoutAgency) is not read, as
        // PLAN-63's rule asks of a migration test.
        return await db.AuditEntries.AsNoTracking().OrderBy(x => x.Id).Select(x => new GatewayAuditEntry
        {
            Id = x.Id,
            OccurredAtUtc = x.OccurredAtUtc,
            SequenceNumber = x.SequenceNumber,
            CorrelationId = x.CorrelationId,
            UserSub = x.UserSub,
            UserName = x.UserName,
            Method = x.Method,
            Path = x.Path,
            QueryString = x.QueryString,
            StatusCode = x.StatusCode,
            ElapsedMs = x.ElapsedMs,
            Decision = x.Decision,
            ClientIp = x.ClientIp,
            UserAgent = x.UserAgent,
            TenantId = x.TenantId,
            ScopeOrgUnitId = x.ScopeOrgUnitId,
            Reason = x.Reason,
            ResourceType = x.ResourceType,
            ResourceId = x.ResourceId,
            ChainKey = x.ChainKey,
            PrevHash = x.PrevHash,
            EventHash = x.EventHash
        }).ToListAsync();
    }

    /// <summary>As <c>AuditChainVerifier</c> walks it: each row's PrevHash is the previous EventHash, and each EventHash its payload's.</summary>
    private static bool Verifies(IReadOnlyList<GatewayAuditEntry> rows)
    {
        var prev = AuditHashChain.GenesisPrevHash;
        foreach (var row in rows)
        {
            if (row.PrevHash != prev || !AuditHashChain.Verify(row))
                return false;
            prev = row.EventHash!;
        }
        return true;
    }

    private static async Task<string> OwnedByAMigratorUnderForceAsync(string admin)
    {
        var role = $"plan68_mig_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database;
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'plan68_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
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
                         WHERE c.table_schema = 'public' AND c.column_name = 'TenantId' LOOP
                    EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', t.table_name);
                    EXECUTE format('ALTER TABLE public.%I FORCE ROW LEVEL SECURITY', t.table_name);
                    EXECUTE format('CREATE POLICY tenant_isolation ON public.%I USING ("TenantId"::text = NULLIF(current_setting(''app.current_tenant'', true), '''')) WITH CHECK ("TenantId"::text = NULLIF(current_setting(''app.current_tenant'', true), ''''))', t.table_name);
                END LOOP;
            END
            $do$;
            """);
        return new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "plan68_pwd" }.ConnectionString;
    }
}
