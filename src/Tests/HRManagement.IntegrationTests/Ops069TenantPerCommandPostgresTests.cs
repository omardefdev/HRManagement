using System.Diagnostics.Metrics;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-4) on PostgreSQL, as a real application role (NOSUPERUSER NOBYPASSRLS, owner of nothing) on a table under TEN-002C's
/// forced row security, applied by the table's owner: the agency is applied on every command and cleared when there is none.
/// One context writes for two agencies in turn; a context with no agency sees nothing and the command is counted (and refused
/// with the test stacks' setting); a pool of one never carries an earlier agency; a rolled-back transaction never leaves the
/// agency it undid; the public scope sees only what a permissive policy admits and writes nothing.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069TenantPerCommandPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid TenantA = Guid.Parse("a0000001-0000-4000-8000-000000000069");
    private static readonly Guid TenantB = Guid.Parse("b0000002-0000-4000-8000-000000000069");

    public sealed class ProbeItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TenantId { get; set; }
        public string Name { get; set; } = "";
        public bool Published { get; set; }
    }

    private sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<ProbeItem> Items => Set<ProbeItem>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<ProbeItem>().ToTable("Ops069Items");
    }

    private static async Task<(string Admin, string App)> PrepareAsync(PostgreSqlFixture postgres, string name)
    {
        var admin = await postgres.CreateDatabaseAsync(TestDatabaseNames.Unique("ops069" + name));
        await ExecAsync(admin, """
            CREATE TABLE "Ops069Items" ("Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "Name" text NOT NULL, "Published" boolean NOT NULL);
            """);
        // TEN-002C as the table's owner, then a permissive SELECT policy for the published rows (the shape of the careers read).
        var harden = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await ExecAsync(admin, harden.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        await ExecAsync(admin, """
            CREATE POLICY ops069_published_probe ON "Ops069Items" AS PERMISSIVE FOR SELECT USING ("Published");
            """);
        var app = await postgres.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        return (admin, app);
    }

    private static async Task ExecAsync(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>A job's tenant context: no HTTP request, the agency comes from <see cref="TenantIdFlow"/>.</summary>
    private static ITenantContext JobContext() => new TenantContext(new HttpContextAccessor());

    private static ProbeContext Context(string cs, bool throwOnMissingTenant = false, ITenantContext? tenant = null) =>
        new(new DbContextOptionsBuilder<ProbeContext>()
            .UseNpgsql(cs)
            .AddInterceptors(new NpgsqlTenantSessionInterceptor(tenant ?? JobContext(), throwOnMissingTenant, logger: null))
            .Options);

    private static string PoolOfOne(string cs) =>
        new NpgsqlConnectionStringBuilder(cs) { MaxPoolSize = 1, MinPoolSize = 0 }.ConnectionString;

    private static async Task<string?> SessionValueAsync(ProbeContext db) =>
        await db.Database.SqlQueryRaw<string>("SELECT coalesce(current_setting('app.current_tenant', true), '') AS \"Value\"").SingleAsync();

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_context_writes_for_two_agencies_in_turn_each_row_under_its_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "two");
        Assert.False(await ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));

        await using (var db = Context(app))
        {
            // The connection stays open across both agencies: before PLAN-69 the second agency's insert kept the first's session
            // value and the policy's WITH CHECK refused it.
            await db.Database.OpenConnectionAsync();
            using (TenantIdFlow.Enter(TenantA))
            {
                db.Items.Add(new ProbeItem { TenantId = TenantA, Name = "a-1" });
                await db.SaveChangesAsync();
            }

            using (TenantIdFlow.Enter(TenantB))
            {
                db.Items.Add(new ProbeItem { TenantId = TenantB, Name = "b-1" });
                await db.SaveChangesAsync();
                Assert.Equal(["b-1"], await db.Items.Select(i => i.Name).ToListAsync());
            }

            using (TenantIdFlow.Enter(TenantA))
                Assert.Equal(["a-1"], await db.Items.Select(i => i.Name).ToListAsync());
        }

        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "Ops069Items" WHERE "Name" = 'a-1' AND "TenantId" = '{TenantA}'"""));
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "Ops069Items" WHERE "Name" = 'b-1' AND "TenantId" = '{TenantB}'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_context_without_an_agency_sees_nothing_is_counted_and_with_the_test_setting_is_refused_by_name()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "none");
        await ExecAsync(admin, $"""
            INSERT INTO "Ops069Items" VALUES ('{Guid.NewGuid()}', '{TenantA}', 'a-hidden', false), ('{Guid.NewGuid()}', '{TenantB}', 'b-hidden', false);
            """);

        var counted = new List<(long Value, string? Table)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == TenantSession.MissingTenantCounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string? table = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "table")
                    table = tag.Value as string;
            }
            lock (counted)
                counted.Add((value, table));
        });
        listener.Start();

        TenantIdFlow.Set(null);
        await using (var db = Context(app))
            Assert.Empty(await db.Items.ToListAsync());
        lock (counted)
            Assert.Contains(counted, c => c is { Value: 1, Table: "Ops069Items" });

        await using (var strict = Context(app, throwOnMissingTenant: true))
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => strict.Items.ToListAsync());
            Assert.Contains("\"Ops069Items\"", refused.Message, StringComparison.Ordinal);
        }

        // A command that touches no tenant table is not the accident (a health check's SELECT 1).
        await using (var strict = Context(app, throwOnMissingTenant: true))
            Assert.Equal(1, await strict.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").SingleAsync());
    }

    /// <summary>
    /// PLAN-69 (D-68-2, AC-05a on the prod-like stack): a platform operator's request with no agency entered is refused by name before
    /// the database is asked — with the production setting and with the test setting alike — and is not counted (the counter is for
    /// code that forgot an agency); TenantIdMiddleware answers it 404. Negative: the same command of a non-operator is still counted.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_platform_operator_outside_an_entered_agency_is_refused_by_name_and_not_counted()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "platform");
        await ExecAsync(admin, $"""INSERT INTO "Ops069Items" VALUES ('{Guid.NewGuid()}', '{TenantA}', 'a-hidden', false);""");

        var counted = 0L;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == TenantSession.MissingTenantCounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "table" && tag.Value as string == "Ops069Items")
                    Interlocked.Add(ref counted, value);
            }
        });
        listener.Start();

        TenantIdFlow.Set(null);
        foreach (var strict in new[] { false, true })
        {
            await using var db = Context(app, throwOnMissingTenant: strict, tenant: new PlatformOperatorWithoutAgency());
            var refused = await Assert.ThrowsAsync<AgencyNotEnteredException>(() => db.Items.ToListAsync());
            Assert.Equal("Ops069Items", refused.Table);
        }

        Assert.Equal(0, Interlocked.Read(ref counted));

        await using (var db = Context(app))
            Assert.Empty(await db.Items.ToListAsync());
        Assert.Equal(1, Interlocked.Read(ref counted));
    }

    private sealed class PlatformOperatorWithoutAgency : ITenantContext
    {
        public Guid? TenantId => TenantIdFlow.Get();

        public bool IsPlatformOperator => true;

        public Guid RequireTenantId() => TenantId ?? throw new InvalidOperationException();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_pool_of_one_never_carries_an_earlier_agency_to_the_next_request()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "pool");
        await ExecAsync(admin, $"""
            INSERT INTO "Ops069Items" VALUES ('{Guid.NewGuid()}', '{TenantA}', 'a-row', false), ('{Guid.NewGuid()}', '{TenantB}', 'b-row', false);
            """);
        var one = PoolOfOne(app);
        var backends = new HashSet<int>();

        async Task<List<string>> RequestAsync(Guid? tenant)
        {
            TenantIdFlow.Set(tenant);
            try
            {
                await using var db = Context(one);
                await db.Database.OpenConnectionAsync();
                backends.Add(((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID);
                var names = await db.Items.Select(i => i.Name).OrderBy(n => n).ToListAsync();
                Assert.Equal(TenantSession.ValueOf(tenant), await SessionValueAsync(db));
                return names;
            }
            finally
            {
                TenantIdFlow.Set(null);
            }
        }

        Assert.Equal(["a-row"], await RequestAsync(TenantA));
        Assert.Equal(["b-row"], await RequestAsync(TenantB));
        Assert.Empty(await RequestAsync(null));
        Assert.Equal(["a-row"], await RequestAsync(TenantA));
        Assert.Single(backends);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task After_a_rolled_back_transaction_the_next_command_runs_under_the_right_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "rollback");
        await ExecAsync(admin, $"""
            INSERT INTO "Ops069Items" VALUES ('{Guid.NewGuid()}', '{TenantA}', 'a-row', false), ('{Guid.NewGuid()}', '{TenantB}', 'b-row', false);
            """);

        await using var db = Context(app);
        await db.Database.OpenConnectionAsync();
        using (TenantIdFlow.Enter(TenantA))
            Assert.Equal(["a-row"], await db.Items.Select(i => i.Name).ToListAsync());

        using (TenantIdFlow.Enter(TenantB))
        {
            await using (var tx = await db.Database.BeginTransactionAsync())
            {
                // B is applied inside the transaction; the rollback undoes it, and the server goes back to A.
                Assert.Equal(["b-row"], await db.Items.Select(i => i.Name).ToListAsync());
                await tx.RollbackAsync();
            }

            Assert.Equal(TenantA.ToString("D"), await ScalarOnOpenConnectionAsync(db));
            // The interceptor forgot what it applied in the transaction, so B is applied again: B's rows, never A's.
            Assert.Equal(["b-row"], await db.Items.Select(i => i.Name).ToListAsync());
        }

        using (TenantIdFlow.Enter(TenantA))
        {
            // A transaction disposed without a commit (no rollback event) is an implicit rollback: A, applied inside it, is undone and
            // the server goes back to B. The next command under A must apply A again, not trust what it applied in the transaction.
            await using (await db.Database.BeginTransactionAsync())
                Assert.Equal(["a-row"], await db.Items.Select(i => i.Name).ToListAsync());
            Assert.Equal(TenantB.ToString("D"), await ScalarOnOpenConnectionAsync(db));
            Assert.Equal(["a-row"], await db.Items.Select(i => i.Name).ToListAsync());
        }
    }

    /// <summary>The session value read without EF (no interceptor), so it shows what the server really holds.</summary>
    private static async Task<string> ScalarOnOpenConnectionAsync(ProbeContext db)
    {
        await using var cmd = ((NpgsqlConnection)db.Database.GetDbConnection()).CreateCommand();
        cmd.CommandText = "SELECT coalesce(current_setting('app.current_tenant', true), '')";
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_public_scope_sees_only_what_a_permissive_policy_admits_and_writes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PrepareAsync(fixture, "public");
        await ExecAsync(admin, $"""
            INSERT INTO "Ops069Items" VALUES
              ('{Guid.NewGuid()}', '{TenantA}', 'a-published', true), ('{Guid.NewGuid()}', '{TenantA}', 'a-draft', false),
              ('{Guid.NewGuid()}', '{TenantB}', 'b-published', true), ('{Guid.NewGuid()}', '{TenantB}', 'b-draft', false);
            """);

        // Even a caller that has an agency (a signed-in visitor of agency A) gets no agency in the session inside the public scope.
        var signedInA = new FixedTenant(TenantA);
        await using var db = Context(app, throwOnMissingTenant: true, tenant: signedInA);
        using (TenantIdFlow.EnterPublicScope())
        {
            Assert.Equal(["a-published", "b-published"], await db.Items.Select(i => i.Name).OrderBy(n => n).ToListAsync());
            db.Items.Add(new ProbeItem { TenantId = TenantA, Name = "public-write", Published = true });
            var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Contains("row-level security", refused.InnerException?.Message ?? "", StringComparison.OrdinalIgnoreCase);
            db.ChangeTracker.Clear();

            // An agency entered inside the public scope is that agency's work again (plus the published rows the policy admits).
            using (TenantIdFlow.Enter(TenantB))
                Assert.Equal(["a-published", "b-draft", "b-published"], await db.Items.Select(i => i.Name).OrderBy(n => n).ToListAsync());
        }

        // Outside the scope the caller's own agency applies again.
        Assert.Equal(["a-draft", "a-published", "b-published"], await db.Items.Select(i => i.Name).OrderBy(n => n).ToListAsync());
        Assert.Equal(0L, await ScalarAsync<long>(admin, """SELECT count(*) FROM "Ops069Items" WHERE "Name" = 'public-write'"""));
    }

    private sealed class FixedTenant(Guid tenantId) : ITenantContext
    {
        public Guid? TenantId => TenantIdFlow.Get() ?? tenantId;

        public bool IsPlatformOperator => false;

        public Guid RequireTenantId() => TenantId ?? throw new InvalidOperationException();
    }
}
