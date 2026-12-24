using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Infrastructure.Migrations;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-79 (P-4, P-6, P-11): where a migration's data step or an index is the guarantee, on PostgreSQL. The two data steps of HR.Health
/// run by a non-superuser owner under forced row security on planted rows of two agencies — an accident's old description moves whole
/// into the clinical field, the duplicate active cards of one employee and provider are suspended (the newest kept, none revoked) — and a
/// second run of each changes nothing. Two activations at once of one employee's two cards of one provider, as <c>hr_health_app</c>
/// (never a superuser): one wins, the index refuses the other.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh079RecordIntegrityPostgresTests(PostgreSqlFixture fixture)
{
    private const string PreviousHealthMigration = "20261223074125_TBH078_Committee";
    private static readonly Guid Agency = Guid.Parse("a0000079-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("a0000079-0000-4000-8000-0000000000b2");

    /// <summary>Every row of the two tables the steps touch, as one fingerprint (a second run must leave it unchanged).</summary>
    private const string Fingerprint = """
        SELECT md5(coalesce((SELECT string_agg(row_to_json(a)::text, '' ORDER BY a."Id") FROM "WorkplaceAccidents" a), '') ||
                   coalesce((SELECT string_agg(row_to_json(c)::text, '' ORDER BY c."Id") FROM "InsuranceCards" c), ''))
        """;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_steps_move_each_old_description_whole_suspend_each_duplicate_card_and_a_second_run_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh079_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(admin).Options))
            await db.GetService<IMigrator>().MigrateAsync(PreviousHealthMigration);

        var described = Guid.NewGuid();
        var undescribed = Guid.NewGuid();
        var otherAgencyAccident = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var otherEmployee = Guid.NewGuid();
        var (oldest, middle, newest, otherProvider, cancelledActive, noProvider1, noProvider2, otherAgencyCard1, otherAgencyCard2) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        string Accident(Guid id, Guid tenant, string description) =>
            $"('{id:D}', '{tenant:D}', now(), now(), '{Guid.NewGuid():D}', '2026-11-02', 'المستودع', '{description}', 0, 0)";
        string Card(Guid id, Guid tenant, Guid who, string? provider, string issued, int status = 1, bool cancelled = false) =>
            $"('{id:D}', '{tenant:D}', now(), now(), '{who:D}', 'M-{id:N}', {(provider is null ? "NULL" : $"'{provider}'")}, '{issued}', '2028-01-01', {status}, {(cancelled ? "true" : "false")})";
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "WorkplaceAccidents" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "AccidentDate", "Location", "Description",
                                              "Severity", "RelatedSickLeaveDays") VALUES
              {Accident(described, Agency, "وصف تجريبي للحادث")},
              {Accident(undescribed, Agency, "")},
              {Accident(otherAgencyAccident, Other, "وصف تجريبي في جهة أخرى")};
            INSERT INTO "InsuranceCards" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "MemberNumber", "Provider", "IssueDate", "ExpiryDate",
                                          "Status", "IsCancelled") VALUES
              {Card(oldest, Agency, employee, "Provider A", "2025-01-01")},
              {Card(middle, Agency, employee, " provider a ", "2025-06-01")},
              {Card(newest, Agency, employee, "PROVIDER A", "2026-01-01")},
              {Card(otherProvider, Agency, employee, "Provider B", "2025-01-01")},
              {Card(cancelledActive, Agency, employee, "Provider A", "2026-06-01", cancelled: true)},
              {Card(noProvider1, Agency, otherEmployee, null, "2025-01-01")},
              {Card(noProvider2, Agency, otherEmployee, "  ", "2025-02-01")},
              {Card(otherAgencyCard1, Other, employee, "Provider A", "2025-01-01")},
              {Card(otherAgencyCard2, Other, employee, "Provider A", "2025-03-01")};
            """);

        // As in production: a non-superuser owner under forced row security runs the migrations.
        var role = $"tbh079_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'tbh079_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
            GRANT CONNECT ON DATABASE "{database}" TO {role};
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            DO $do$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                    EXECUTE format('ALTER TABLE public.%I OWNER TO {role}', t.tablename);
                END LOOP;
            END
            $do$;
            ALTER TABLE "WorkplaceAccidents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "WorkplaceAccidents" FORCE ROW LEVEL SECURITY;
            ALTER TABLE "InsuranceCards" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "InsuranceCards" FORCE ROW LEVEL SECURITY;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "tbh079_pwd" }.ConnectionString;
        await using (var migrator = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(owner).Options))
            await migrator.Database.MigrateAsync();

        // The accident: its description whole in the clinical column, the administrative one empty; an empty one is left as it was.
        string Accidents(Guid id) => $"SELECT (\"Description\" = '')::text || '|' || coalesce(\"MedicalDescription\", '-') FROM \"WorkplaceAccidents\" WHERE \"Id\"='{id:D}'";
        Assert.Equal("true|وصف تجريبي للحادث", await Pol047Pg.ScalarAsync<string>(admin, Accidents(described)));
        Assert.Equal("true|-", await Pol047Pg.ScalarAsync<string>(admin, Accidents(undescribed)));
        Assert.Equal("true|وصف تجريبي في جهة أخرى", await Pol047Pg.ScalarAsync<string>(admin, Accidents(otherAgencyAccident)));

        // The cards: per agency, employee and provider the newest stays active; the others are suspended with the reason; none revoked.
        string Cards(Guid id) => $"SELECT \"Status\"::text || '|' || \"IsCancelled\"::text || '|' || coalesce(\"SuspensionReason\", '-') FROM \"InsuranceCards\" WHERE \"Id\"='{id:D}'";
        var suspended = $"2|false|{InsuranceLifecycleRules.DuplicateSuspensionReason}";
        Assert.Equal("1|false|-", await Pol047Pg.ScalarAsync<string>(admin, Cards(newest)));
        Assert.Equal(suspended, await Pol047Pg.ScalarAsync<string>(admin, Cards(oldest)));
        Assert.Equal(suspended, await Pol047Pg.ScalarAsync<string>(admin, Cards(middle)));
        Assert.Equal("1|false|-", await Pol047Pg.ScalarAsync<string>(admin, Cards(otherProvider)));
        Assert.Equal("1|true|-", await Pol047Pg.ScalarAsync<string>(admin, Cards(cancelledActive)));
        Assert.Equal("1|false|-", await Pol047Pg.ScalarAsync<string>(admin, Cards(noProvider2)));
        Assert.Equal(suspended, await Pol047Pg.ScalarAsync<string>(admin, Cards(noProvider1)));
        Assert.Equal("1|false|-", await Pol047Pg.ScalarAsync<string>(admin, Cards(otherAgencyCard2)));
        Assert.Equal(suspended, await Pol047Pg.ScalarAsync<string>(admin, Cards(otherAgencyCard1)));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"InsuranceCards\" WHERE \"Status\" = 4"));

        // A second run of each step changes nothing, and forced row security is back.
        var before = await Pol047Pg.ScalarAsync<string>(admin, Fingerprint);
        await Pol047Pg.ExecAsync(owner, TBH079_AccidentMedicalDescription.DataStep);
        await Pol047Pg.ExecAsync(owner, TBH079_RecordIntegrity.DuplicateCardsStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, Fingerprint));
        foreach (var table in new[] { "WorkplaceAccidents", "InsuranceCards" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_activations_at_once_of_one_employees_cards_of_one_provider_leave_one_active()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh079_card_{Guid.NewGuid():N}"[..40]);
        await using (var db = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));

        HealthDbContext AppContext()
        {
            var tenant = new Msg040FixedTenant(Agency);
            return new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(app)
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options, tenant);
        }

        var employee = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var first = new InsuranceCard { EmployeeId = employee, MemberNumber = "M-79-1", Provider = "Provider A", IssueDate = today, ExpiryDate = today.AddYears(1) };
        var second = new InsuranceCard { EmployeeId = employee, MemberNumber = "M-79-2", Provider = "provider a", IssueDate = today, ExpiryDate = today.AddYears(1) };
        await using (var db = AppContext())
        {
            db.InsuranceCards.AddRange(first, second);
            await db.SaveChangesAsync();
        }

        // Each activation reads its card, both pass the check before either writes, then both save at once.
        await using var one = AppContext();
        await using var two = AppContext();
        var a = await one.InsuranceCards.SingleAsync(c => c.Id == first.Id);
        var b = await two.InsuranceCards.SingleAsync(c => c.Id == second.Id);
        InsuranceLifecycleRules.Activate(a);
        InsuranceLifecycleRules.Activate(b);
        var results = await Task.WhenAll(Attempt(one), Attempt(two));

        Assert.Equal(1, results.Count(ok => ok));
        await using var check = AppContext();
        Assert.Equal(1, await check.InsuranceCards.CountAsync(c => c.EmployeeId == employee && c.Status == InsuranceCardStatus.Active));

        // A card of another provider of the same employee is activated beside it.
        var third = new InsuranceCard { EmployeeId = employee, MemberNumber = "M-79-3", Provider = "Provider B", IssueDate = today, ExpiryDate = today.AddYears(1) };
        check.InsuranceCards.Add(third);
        await check.SaveChangesAsync();
        InsuranceLifecycleRules.Activate(third);
        await check.SaveChangesAsync();
        Assert.Equal(2, await check.InsuranceCards.CountAsync(c => c.EmployeeId == employee && c.Status == InsuranceCardStatus.Active));
    }

    private static async Task<bool> Attempt(HealthDbContext db)
    {
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return false;
        }
    }
}
