using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Migrations;
using HR.Training.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-80 (P-5, P-12): one open enrollment per agency, course and employee, on PostgreSQL. Two approvals at once of two nominations of
/// one employee and course, as <c>hr_training_app</c> under forced row security: one enrollment with its checklist, the other refused and
/// its nomination still pending. The migration's data step, run by a non-superuser owner under forced row security on planted rows of two
/// agencies: duplicates cancelled (the newest kept, a completed one untouched), every open enrollment without a first step given its four
/// rows with the nomination's or the fixed evidence; a second run changes nothing.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh080EnrollmentUniquenessTests(PostgreSqlFixture fixture)
{
    private const string PreviousTrainingMigration = "20261225090242_TBH080_ActorsAndConcurrency";
    private static readonly Guid Agency = Guid.Parse("a0000080-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("a0000080-0000-4000-8000-0000000000b2");

    private const string Fingerprint = """
        SELECT md5(coalesce((SELECT string_agg(row_to_json(e)::text, '' ORDER BY e."Id") FROM "TrainingEnrollments" e), '') ||
                   coalesce((SELECT string_agg(row_to_json(c)::text, '' ORDER BY c."Id") FROM "TrainingChecklists" c), ''))
        """;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_at_once_for_one_employee_and_course_make_one_enrollment_with_its_checklist()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh080_enr_{Guid.NewGuid():N}"[..40]);
        await using (var db = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));

        TrainingDbContext AppContext()
        {
            var tenant = new Msg040FixedTenant(Agency);
            return new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(app)
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options, tenant);
        }

        var employee = Guid.NewGuid();
        var course = new TrainingCourse { Code = $"T80-{Guid.NewGuid():N}"[..12], TitleAr = "دورة اختبار", DurationDays = 2 };
        var first = new TrainingNomination { EmployeeId = employee, CourseId = course.Id, NominatedBy = Guid.NewGuid(), NominatedAt = DateTime.UtcNow };
        var second = new TrainingNomination { EmployeeId = employee, CourseId = course.Id, NominatedBy = Guid.NewGuid(), NominatedAt = DateTime.UtcNow };
        await using (var db = AppContext())
        {
            db.TrainingCourses.Add(course);
            db.TrainingNominations.AddRange(first, second);
            await db.SaveChangesAsync();
        }

        var approver = Guid.NewGuid();
        async Task<EnrollmentOutcome> ApproveAsync(Guid nominationId)
        {
            await using var db = AppContext();
            var n = await db.TrainingNominations.SingleAsync(x => x.Id == nominationId);
            n.Status = ApprovalStatus.Approved;
            n.DecidedBy = approver;
            n.DecidedAt = DateTime.UtcNow;
            return await new TrainingEnrollmentService(db).EnrollFromNominationAsync(n, approver);
        }

        var outcomes = await Task.WhenAll(ApproveAsync(first.Id), ApproveAsync(second.Id));
        Assert.Equal(1, outcomes.Count(o => o.Enrolled));
        Assert.Equal(TrainingEnrollmentRules.OpenEnrollmentExists, outcomes.Single(o => !o.Enrolled).Refusal);

        await using var check = AppContext();
        var enrollment = await check.TrainingEnrollments.SingleAsync(e => e.EmployeeId == employee && e.CourseId == course.Id);
        var steps = await check.TrainingChecklists.Where(c => c.EnrollmentId == enrollment.Id).OrderBy(c => c.Step).ToListAsync();
        Assert.Equal(Enum.GetValues<TrainingChecklistStep>(), steps.Select(s => s.Step));
        var enrolledStep = steps[0];
        Assert.True(enrolledStep.IsCompleted);
        Assert.Equal(approver, enrolledStep.CompletedBy);
        Assert.Equal(TrainingEnrollmentRules.NominationEvidence(enrollment.NominationId!.Value), enrolledStep.EvidenceRef);
        Assert.Equal((EnrollmentBasis?)EnrollmentBasis.Nomination, enrollment.Basis);
        Assert.Equal(approver, enrollment.EnrolledBy);

        // The refused nomination is still pending; the winner is approved.
        var statuses = await check.TrainingNominations.Where(n => n.Id == first.Id || n.Id == second.Id).Select(n => n.Status).ToListAsync();
        Assert.Equal(new[] { ApprovalStatus.Approved, ApprovalStatus.Pending }.OrderBy(s => s), statuses.OrderBy(s => s));

        // A completed enrollment does not stand in the way of a new one.
        enrollment.Status = EnrollmentStatus.Completed;
        await check.SaveChangesAsync();
        var again = await new TrainingEnrollmentService(check).EnrollDirectlyAsync(course.Id, employee, "إعادة الدورة بقرار المعتمد", approver);
        Assert.True(again.Enrolled, again.Refusal);
        Assert.Equal(TrainingEnrollmentRules.DirectEvidence(approver),
            await check.TrainingChecklists.Where(c => c.EnrollmentId == again.Enrollment!.Id && c.Step == TrainingChecklistStep.Enrolled)
                .Select(c => c.EvidenceRef).SingleAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_step_cancels_duplicates_gives_each_open_enrollment_its_first_step_and_a_second_run_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh080_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(admin).Options))
            await db.GetService<IMigrator>().MigrateAsync(PreviousTrainingMigration);

        var (course, otherCourse) = (Guid.NewGuid(), Guid.NewGuid());
        var (employee, nominated, bare, otherAgencyEmployee) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (oldest, middle, newest, completed, nominatedEnrollment, bareEnrollment, withSteps, otherOld, otherNew) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (unmarked, unmarkedEmployee) = (Guid.NewGuid(), Guid.NewGuid());
        var (approvedNomination, rejectedNomination) = (Guid.NewGuid(), Guid.NewGuid());
        string Course(Guid id, Guid tenant) => $"('{id:D}', '{tenant:D}', now(), now(), 'C80-{id:N}', 'دورة', 1)";
        string Enrollment(Guid id, Guid tenant, Guid who, Guid what, string at, int status) =>
            $"('{id:D}', '{tenant:D}', now(), now(), '{what:D}', '{who:D}', '{at}', {status})";
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "TrainingCourses" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Code", "TitleAr", "DurationDays") VALUES
              {Course(course, Agency)}, {Course(otherCourse, Other)};
            INSERT INTO "TrainingEnrollments" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "CourseId", "EmployeeId", "EnrolledAt", "Status") VALUES
              {Enrollment(oldest, Agency, employee, course, "2025-01-01", 0)},
              {Enrollment(middle, Agency, employee, course, "2025-06-01", 1)},
              {Enrollment(newest, Agency, employee, course, "2026-01-01", 0)},
              {Enrollment(completed, Agency, employee, course, "2026-02-01", 2)},
              {Enrollment(nominatedEnrollment, Agency, nominated, course, "2026-03-01", 0)},
              {Enrollment(bareEnrollment, Agency, bare, course, "2026-03-01", 1)},
              {Enrollment(withSteps, Agency, otherAgencyEmployee, course, "2026-03-01", 0)},
              {Enrollment(otherOld, Other, otherAgencyEmployee, otherCourse, "2026-01-01", 0)},
              {Enrollment(otherNew, Other, otherAgencyEmployee, otherCourse, "2026-04-01", 0)},
              {Enrollment(unmarked, Agency, unmarkedEmployee, course, "2026-03-05", 0)};
            INSERT INTO "TrainingNominations" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "CourseId", "NominatedAt", "Status") VALUES
              ('{approvedNomination:D}', '{Agency:D}', now(), now(), '{nominated:D}', '{course:D}', '2026-02-20', 1),
              ('{rejectedNomination:D}', '{Agency:D}', now(), now(), '{bare:D}', '{course:D}', '2026-02-20', 2);
            INSERT INTO "TrainingChecklists" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EnrollmentId", "Step", "IsCompleted", "IsRequired",
                                              "OwnerRole", "SlaHours", "EvidenceRef", "CompletedAt") VALUES
              (gen_random_uuid(), '{Agency:D}', now(), now(), '{withSteps:D}', 0, true, true, 'hr-training', 24, 'enrollment:{withSteps:D}', now()),
              (gen_random_uuid(), '{Agency:D}', now(), now(), '{withSteps:D}', 1, false, true, 'hr-training', 720, NULL, NULL),
              (gen_random_uuid(), '{Agency:D}', now(), now(), '{unmarked:D}', 0, false, true, 'hr-training', 24, NULL, NULL);
            """);

        // As in production: a non-superuser owner under forced row security runs the migrations.
        var role = $"tbh080_owner_{Guid.NewGuid():N}"[..24];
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
            ALTER TABLE "TrainingEnrollments" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "TrainingEnrollments" FORCE ROW LEVEL SECURITY;
            ALTER TABLE "TrainingChecklists" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "TrainingChecklists" FORCE ROW LEVEL SECURITY;
            ALTER TABLE "TrainingNominations" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "TrainingNominations" FORCE ROW LEVEL SECURITY;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "tbh080_pwd" }.ConnectionString;
        await using (var migrator = new TrainingDbContext(new DbContextOptionsBuilder<TrainingDbContext>().UseNpgsql(owner).Options))
            await migrator.Database.MigrateAsync();

        string Status(Guid id) =>
            $"SELECT \"Status\"::text || '|' || coalesce(\"CancellationReason\", '-') FROM \"TrainingEnrollments\" WHERE \"Id\"='{id:D}'";
        const string duplicate = "3|تسجيل مكرر — أُلغي عند فرض تسجيل مفتوح واحد لكل موظف ودورة";
        Assert.Equal("0|-", await Pol047Pg.ScalarAsync<string>(admin, Status(newest)));
        Assert.Equal(duplicate, await Pol047Pg.ScalarAsync<string>(admin, Status(oldest)));
        Assert.Equal(duplicate, await Pol047Pg.ScalarAsync<string>(admin, Status(middle)));
        Assert.Equal("2|-", await Pol047Pg.ScalarAsync<string>(admin, Status(completed)));
        Assert.Equal("0|-", await Pol047Pg.ScalarAsync<string>(admin, Status(otherNew)));
        Assert.Equal(duplicate, await Pol047Pg.ScalarAsync<string>(admin, Status(otherOld)));

        // Every open enrollment has its four steps, the first marked with the nomination's evidence or the fixed word; nobody marked it.
        string Steps(Guid id) => $"""
            SELECT count(*)::text || '|' || coalesce((SELECT "EvidenceRef" || '|' || "IsCompleted"::text || '|' || coalesce("CompletedBy"::text, '-')
                FROM "TrainingChecklists" WHERE "EnrollmentId"='{id:D}' AND "Step" = 0), 'none')
            FROM "TrainingChecklists" WHERE "EnrollmentId"='{id:D}'
            """;
        Assert.Equal($"4|nomination:{approvedNomination:D}|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(nominatedEnrollment)));
        Assert.Equal("4|before-plan-80|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(bareEnrollment)));
        Assert.Equal("4|before-plan-80|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(newest)));
        Assert.Equal("4|before-plan-80|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(otherNew)));
        // One that had its first step keeps it as it was.
        Assert.Equal($"2|enrollment:{withSteps:D}|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(withSteps)));
        // One whose first step existed unmarked (an older Create stopped half-way) is marked, and gets nothing else.
        Assert.Equal("1|before-plan-80|true|-", await Pol047Pg.ScalarAsync<string>(admin, Steps(unmarked)));
        // A cancelled duplicate and a completed enrollment get nothing.
        Assert.Equal("0|none", await Pol047Pg.ScalarAsync<string>(admin, Steps(oldest)));
        Assert.Equal("0|none", await Pol047Pg.ScalarAsync<string>(admin, Steps(completed)));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin,
            """SELECT count(*) FROM (SELECT 1 FROM "TrainingEnrollments" WHERE "Status" IN (0, 1) GROUP BY "TenantId", "CourseId", "EmployeeId" HAVING count(*) > 1) d"""));

        var before = await Pol047Pg.ScalarAsync<string>(admin, Fingerprint);
        await Pol047Pg.ExecAsync(owner, TBH080_OneOpenEnrollment.OpenEnrollmentStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, Fingerprint));
        foreach (var table in new[] { "TrainingEnrollments", "TrainingChecklists", "TrainingNominations" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }
}
