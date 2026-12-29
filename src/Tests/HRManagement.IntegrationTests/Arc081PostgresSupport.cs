using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Records.Archive.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81: a service's database as the migrator leaves it — migrated, its row security forced (TEN-002C) — and a context of one agency over the
/// service's application role, which no policy exempts.
/// </summary>
internal static class Arc081Pg
{
    public static readonly Guid Agency = Guid.Parse("a0000081-0000-4000-8000-0000000000a1");
    public static readonly Guid OtherAgency = Guid.Parse("a0000081-0000-4000-8000-0000000000b2");

    public static async Task<(string Admin, string App)> DatabaseAsync<TContext>(
        PostgreSqlFixture fixture, string name, Func<DbContextOptions<TContext>, TContext> create, string? upTo = null)
        where TContext : DbContext
    {
        var admin = await fixture.CreateDatabaseAsync($"arc081_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = create(new DbContextOptionsBuilder<TContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync(upTo);
        await HardenAsync(admin);
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        return (admin, app);
    }

    public static async Task HardenAsync(string admin)
    {
        var script = await System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>A login role that owns every table and no more — what the migrator is on the servers: forced row security holds it too.</summary>
    public static async Task<string> OwnerAsync(string admin)
    {
        var role = $"arc081_owner_{Guid.NewGuid():N}"[..28];
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'arc081_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            DO $do$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                    EXECUTE format('ALTER TABLE public.%I OWNER TO {role}', t.tablename);
                END LOOP;
            END
            $do$;
            """);
        return new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "arc081_pwd" }.ConnectionString;
    }

    /// <summary>Rows planted as the administrator, foreign keys and policies aside.</summary>
    public static Task PlantAsync(string admin, string sql) =>
        Pol047Pg.ExecAsync(admin, $"SET session_replication_role = replica;\n{sql}\nSET session_replication_role = origin;");

    public static DbContextOptions<TContext> Options<TContext>(string app, Guid agency) where TContext : DbContext
    {
        var tenant = new Msg040FixedTenant(agency);
        return new DbContextOptionsBuilder<TContext>().UseNpgsql(app)
            .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options;
    }

    public static ArchiveDbContext Archive(string app, Guid? agency = null) =>
        new(Options<ArchiveDbContext>(app, agency ?? Agency), new Msg040FixedTenant(agency ?? Agency));
}
