using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Migrations;
using HR.Training.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-80 (P-8, P-9, P-12): the one register of certificates on PostgreSQL. The migration's data step, run by a non-superuser owner under
/// forced row security on planted certificates of two agencies: codes of the right shape, all different, each with its index row naming
/// its agency; old numbers kept; a revoked one still revoked and none revoked by the step; no holder's name; a completed enrollment with no
/// number and an open one left out; a second run a no-op. The public lookup, as <c>hr_training_app</c> with the missing-agency refusal on:
/// with no agency in the session it finds a certificate of either agency through the index and reads it inside that agency; a session of
/// one agency does not read the other's certificate; a tenant table read with no agency is still refused. No code is recorded.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh080CertificateRegisterTests(PostgreSqlFixture fixture)
{
    private const string PreviousTrainingMigration = "20261225095758_TBH080_MissionDecision";
    private static readonly Guid Agency = Guid.Parse("a0000080-0000-4000-8000-0000000000d4");
    private static readonly Guid Other = Guid.Parse("a0000080-0000-4000-8000-0000000000e5");

    private const string Fingerprint = """
        SELECT md5(coalesce((SELECT string_agg(row_to_json(c)::text, '' ORDER BY c."Id") FROM "TrainingCertificates" c), '') ||
                   coalesce((SELECT string_agg(row_to_json(i)::text, '' ORDER BY i."Code") FROM "TrainingCertificateCodes" i), ''))
        """;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_step_puts_every_certificate_in_the_register_under_a_new_code_and_a_second_run_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh080_cer_{Guid.NewGuid():N}"[..40]);
        await using (var db = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(admin).Options))
            await db.GetService<IMigrator>().MigrateAsync(PreviousTrainingMigration);

        var (course, eCourse) = (Guid.NewGuid(), Guid.NewGuid());
        var (numbered, graded, unnumbered, open) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (learning, revokedLearning) = (Guid.NewGuid(), Guid.NewGuid());
        var employee = Guid.NewGuid();
        string Enrollment(Guid id, int status, string? number, decimal? score) =>
            $"('{id:D}', '{Agency:D}', now(), now(), '{course:D}', '{employee:D}', '2026-05-01', {status}, {(number is null ? "NULL" : $"'{number}'")}, {(score is null ? "NULL" : score.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))})";
        string Learner(Guid id) =>
            $"('{id:D}', '{Other:D}', now(), now(), '{eCourse:D}', '{Guid.NewGuid():D}', '2026-04-01', 100, 2, '2026-04-20')";
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "TrainingCourses" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Code", "TitleAr", "DurationDays") VALUES
              ('{course:D}', '{Agency:D}', now(), now(), 'C80-{course:N}', 'إدارة الأداء', 3);
            INSERT INTO "TrainingEnrollments" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "CourseId", "EmployeeId", "EnrolledAt", "Status",
                                               "CertificateNo", "FinalScore") VALUES
              {Enrollment(numbered, 2, "CERT-OLD-0001", 55m)},
              {Enrollment(graded, 2, "CERT-OLD-0002", 91m)},
              {Enrollment(unnumbered, 2, null, 80m)},
              {Enrollment(open, 0, null, null)};
            INSERT INTO "TrainingResults" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EnrollmentId", "Score", "GradedAt") VALUES
              (gen_random_uuid(), '{Agency:D}', now(), now(), '{graded:D}', 91, '2026-05-20');
            INSERT INTO "ELearningCourses" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Code", "TitleAr", "EstimatedHours", "IsPublished") VALUES
              ('{eCourse:D}', '{Other:D}', now(), now(), 'E80-{eCourse:N}'::varchar(50), 'السلامة المهنية', 4, true);
            INSERT INTO "LearningEnrollments" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "ELearningCourseId", "EmployeeId", "EnrolledAt",
                                               "ProgressPercent", "Status", "CompletedAt") VALUES
              {Learner(learning)}, {Learner(revokedLearning)};
            INSERT INTO "LearningCertificates" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "LearningEnrollmentId", "CertificateNo", "IssuedAt",
                                                "IsRevoked", "RevokedAt") VALUES
              (gen_random_uuid(), '{Other:D}', now(), now(), '{learning:D}', 'ELC-OLD-0001', '2026-04-20', false, NULL),
              (gen_random_uuid(), '{Other:D}', now(), now(), '{revokedLearning:D}', 'ELC-OLD-0002', '2026-04-20', true, '2026-04-25');
            """);

        // As in production: a non-superuser owner under forced row security runs the migrations.
        var role = $"tbh080_cown_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'tbh080_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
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
            DO $do$
            DECLARE t text;
            BEGIN
                FOREACH t IN ARRAY ARRAY['TrainingEnrollments', 'TrainingCourses', 'TrainingResults', 'LearningCertificates', 'LearningEnrollments', 'ELearningCourses']
                LOOP
                    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
                    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
                END LOOP;
            END
            $do$;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "tbh080_pwd" }.ConnectionString;
        await using (var migrator = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(owner).Options))
            await migrator.Database.MigrateAsync();

        string Row(int kind, Guid enrollment) => $"""
            SELECT coalesce((SELECT c."TenantId"::text || '|' || c."Status"::text || '|' || coalesce(c."LegacyNumber", '-') || '|' ||
                                    coalesce(c."HolderMaskedName", '-') || '|' || c."CourseTitleAr" || '|' || coalesce(c."Score"::text, '-') || '|' ||
                                    (c."Code" ~ '^[0-9A-HJKMNP-TV-Z]{"{"}16{"}"}$')::text || '|' || coalesce(i."AgencyId"::text, 'no-index')
                             FROM "TrainingCertificates" c LEFT JOIN "TrainingCertificateCodes" i ON i."Code" = c."Code"
                             WHERE c."Kind" = {kind} AND c."EnrollmentId" = '{enrollment:D}'), 'none')
            """;
        Assert.Equal($"{Agency:D}|0|CERT-OLD-0001|-|إدارة الأداء|55|true|{Agency:D}", await Pol047Pg.ScalarAsync<string>(admin, Row(0, numbered)));
        Assert.Equal($"{Agency:D}|0|CERT-OLD-0002|-|إدارة الأداء|91|true|{Agency:D}", await Pol047Pg.ScalarAsync<string>(admin, Row(0, graded)));
        Assert.Equal($"{Other:D}|0|ELC-OLD-0001|-|السلامة المهنية|100|true|{Other:D}", await Pol047Pg.ScalarAsync<string>(admin, Row(1, learning)));
        Assert.Equal($"{Other:D}|1|ELC-OLD-0002|-|السلامة المهنية|100|true|{Other:D}", await Pol047Pg.ScalarAsync<string>(admin, Row(1, revokedLearning)));
        Assert.Equal("none", await Pol047Pg.ScalarAsync<string>(admin, Row(0, unnumbered)));
        Assert.Equal("none", await Pol047Pg.ScalarAsync<string>(admin, Row(0, open)));
        // The graded one is issued at its grading; a revoked one keeps its day of revocation, and the step revokes nothing else.
        Assert.Equal("2026-05-20", await Pol047Pg.ScalarAsync<string>(admin,
            $"SELECT to_char(\"IssuedAt\", 'YYYY-MM-DD') FROM \"TrainingCertificates\" WHERE \"EnrollmentId\" = '{graded:D}'"));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"TrainingCertificates\" WHERE \"Status\" = 1 AND \"RevokedAt\" IS NOT NULL"));
        Assert.Equal(4L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(DISTINCT \"Code\") FROM \"TrainingCertificates\""));
        Assert.Equal(4L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"TrainingCertificateCodes\""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin,
            "SELECT count(*) FROM \"TrainingCertificateCodes\" i WHERE NOT EXISTS (SELECT 1 FROM \"TrainingCertificates\" c WHERE c.\"Code\" = i.\"Code\")"));
        // The index is a table of no agency: no TenantId column, nothing beside the code and the agency.
        Assert.Equal("AgencyId,Code", await Pol047Pg.ScalarAsync<string>(admin,
            "SELECT string_agg(column_name, ',' ORDER BY column_name) FROM information_schema.columns WHERE table_name = 'TrainingCertificateCodes'"));

        var before = await Pol047Pg.ScalarAsync<string>(admin, Fingerprint);
        await Pol047Pg.ExecAsync(owner, TBH080_CertificateRegister.CertificateRegisterStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, Fingerprint));
        foreach (var table in new[] { "TrainingEnrollments", "TrainingCourses", "LearningCertificates", "LearningEnrollments", "ELearningCourses" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_public_lookup_finds_either_agencys_certificate_through_the_index_and_no_agency_reads_another()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh080_pub_{Guid.NewGuid():N}"[..40]);
        await using (var db = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));

        // The host's context: its agency is the flow's (as for an anonymous request), and a tenant table read with none is refused.
        TrainingDbContext Context()
        {
            var tenant = FlowTenantContext.Instance;
            return new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(app)
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant, throwOnMissingTenant: true, logger: null)).Options, tenant);
        }

        async Task<string> IssueAsync(Guid agency, string title)
        {
            using var _ = TenantIdFlow.Enter(agency);
            await using var db = Context();
            var code = CertificateCode.New();
            db.TrainingCertificates.Add(new TrainingCertificate
            {
                Code = code,
                Kind = CertificateKind.Classroom,
                EnrollmentId = Guid.NewGuid(),
                EmployeeId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseTitleAr = title,
                Score = 88m,
                HolderMaskedName = "س*** ن***",
                IssuedAt = DateTime.UtcNow
            });
            db.TrainingCertificateCodes.Add(new TrainingCertificateCode { Code = code, AgencyId = agency });
            await db.SaveChangesAsync();
            return code;
        }

        var inAgency = await IssueAsync(Agency, "دورة الجهة الأولى");
        var inOther = await IssueAsync(Other, "دورة الجهة الثانية");

        Assert.Null(TenantIdFlow.Get());
        await using (var db = Context())
        {
            var lookup = new TrainingCertificatePublicLookup(db);
            var first = await lookup.FindAsync(CertificateCode.Format(inAgency).ToLowerInvariant());
            var second = await lookup.FindAsync(inOther);
            Assert.Equal(("دورة الجهة الأولى", false, "س*** ن***"), (first!.CourseTitleAr, first.Revoked, first.HolderMaskedName));
            Assert.Equal("دورة الجهة الثانية", second!.CourseTitleAr);
            // Unknown, malformed and an old number are one answer.
            Assert.Null(await lookup.FindAsync(CertificateCode.New()));
            Assert.Null(await lookup.FindAsync("not-a-code"));
            Assert.Null(await lookup.FindAsync("CERT-ADM-101-20260612-ABCDEF"));
            Assert.Null(TenantIdFlow.Get());

            // A tenant table read with no agency is still refused.
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.TrainingCertificates.AsNoTracking().ToListAsync());
        }

        // A session of one agency does not read the other's certificate.
        using (TenantIdFlow.Enter(Agency))
        {
            await using var db = Context();
            Assert.Equal(0, await db.TrainingCertificates.AsNoTracking().IgnoreQueryFilters().CountAsync(c => c.Code == inOther));
            Assert.Equal(1, await db.TrainingCertificates.AsNoTracking().CountAsync(c => c.Code == inAgency));
        }
    }
}
