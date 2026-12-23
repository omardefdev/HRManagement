using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Infrastructure.Migrations;
using HR.Health.Infrastructure.Services;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Consumers;
using HR.Movements.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Services;
using MovementsRevisedConsumer = HR.Movements.Infrastructure.Consumers.MedicalDecisionRevisedConsumer;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-78 (P-12): where an index or a mark is the guarantee, on PostgreSQL as the services' app role (never a superuser) under forced row
/// security, with an injected clock. HR.Health: the two data steps on planted rows (what is carried, what is not, a second run) and an
/// approval twice at once (one message in the outbox), a member's vote twice (one). Payroll: one decision twice and at once (one request),
/// an approval twice at once (one adjustment), a revision in each of the three states and before its original. HR.Movements: one decision
/// at once (one request), an approval and a revision at once (one wins, the other refused cleanly), a revision before its original.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh078DecisionEffectsTests(PostgreSqlFixture fixture)
{
    private const string PreviousHealthMigration = "20261209165220_OPS069_KnownTenants";
    private static readonly Guid Agency = Guid.Parse("a0000078-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("a0000078-0000-4000-8000-0000000000b2");
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<(string Admin, string App)> DatabaseAsync<TContext>(string name, Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        var admin = await fixture.CreateDatabaseAsync($"tbh078_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = create(new DbContextOptionsBuilder<TContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        return (admin, app);
    }

    private static DbContextOptions<TContext> AppOptions<TContext>(string app, Guid? tenant = null) where TContext : DbContext
    {
        var context = new Msg040FixedTenant(tenant ?? Agency);
        return new DbContextOptionsBuilder<TContext>().UseNpgsql(app)
            .AddInterceptors(new TenantIdStampInterceptor(context), new NpgsqlTenantSessionInterceptor(context)).Options;
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.SetupGet(c => c.MessageId).Returns(NewId.NextGuid());
        context.SetupGet(c => c.Headers).Returns(Mock.Of<Headers>());
        return context.Object;
    }

    private static IMedicalDecisionIssued Issued(Guid employee, Guid decision, string code, decimal? amount = null, string? reference = null) =>
        Mock.Of<IMedicalDecisionIssued>(m =>
            m.EmployeeId == employee && m.DecisionId == decision && m.CorrelationId == decision.ToString() && m.MedicalRef == code
            && m.EffectiveDate == new DateTime(2027, 3, 17, 0, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "HR.Health" && m.Notes == ""
            && m.CompensationAmount == amount && m.LegalReference == reference && m.ReviewDate == (DateTime?)null);

    private static IMedicalDecisionRevised Revised(Guid employee, Guid original, string code, Guid? revision = null) =>
        Mock.Of<IMedicalDecisionRevised>(m =>
            m.EmployeeId == employee && m.OriginalDecisionId == original && m.OriginalMedicalRef == code && m.RevisionId == (revision ?? Guid.NewGuid())
            && m.RevisedAt == Now.UtcDateTime && m.SourceSystem == "HR.Health");

    /// <summary>Runs <paramref name="work"/> on its own connection, catching a save the database refused (an index or a token).</summary>
    private static async Task<bool> RefusedAsync(Func<Task> work)
    {
        try
        {
            await work();
            return false;
        }
        catch (DbUpdateException)
        {
            return true;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------- HR.Health

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_steps_carry_each_old_consent_once_invent_none_mark_every_older_report_and_a_second_run_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"tbh078_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(admin).Options))
            await db.GetService<IMigrator>().MigrateAsync(PreviousHealthMigration);

        var full = Guid.NewGuid();
        var withdrawn = Guid.NewGuid();
        var noPurpose = Guid.NewGuid();
        var noTime = Guid.NewGuid();
        var blank = Guid.NewGuid();
        var otherAgency = Guid.NewGuid();
        var report = Guid.NewGuid();
        var given = new DateTime(2026, 5, 1, 7, 30, 0, DateTimeKind.Utc);
        string Row(Guid id, Guid tenant, string? at, string? purpose, string? expires = null, string? withdrawnAt = null) =>
            $"('{id:D}', '{tenant:D}', now(), now(), '{Guid.NewGuid():D}', false, {at ?? "NULL"}, {purpose ?? "NULL"}, {expires ?? "NULL"}, {withdrawnAt ?? "NULL"})";
        var at = $"'{given:yyyy-MM-dd HH:mm:ss}+00'";
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "MedicalRecords" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "IsCancelled", "ConsentGivenAt", "ConsentPurpose",
                                          "ConsentExpiresAt", "ConsentWithdrawnAt") VALUES
              {Row(full, Agency, at, "'فحص دوري'", "'2027-05-01 07:30:00+00'")},
              {Row(withdrawn, Agency, at, "'متابعة'", null, "'2026-09-01 08:00:00+00'")},
              {Row(noPurpose, Agency, at, null)},
              {Row(noTime, Agency, null, "'غرض بلا وقت'")},
              {Row(blank, Agency, at, "'  '")},
              {Row(otherAgency, Other, at, "'جهة أخرى'")};
            INSERT INTO "MedicalCommitteeReports" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "MedicalRecordId", "CommitteeDate", "Findings", "Recommendation")
              VALUES ('{report:D}', '{Agency:D}', now(), now(), '{full:D}', '2026-06-01', 'نتائج', 2);
            """);

        // As in production: a non-superuser owner under forced row security runs the migration.
        var role = $"tbh078_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'tbh078_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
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
            ALTER TABLE "MedicalRecords" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "MedicalRecords" FORCE ROW LEVEL SECURITY;
            ALTER TABLE "MedicalCommitteeReports" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "MedicalCommitteeReports" FORCE ROW LEVEL SECURITY;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "tbh078_pwd" }.ConnectionString;
        await using (var migrator = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(owner).Options))
            await migrator.Database.MigrateAsync();

        string Consents(Guid record) => $"SELECT count(*) FROM \"MedicalConsents\" WHERE \"MedicalRecordId\"='{record:D}'";
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, Consents(full) + " AND \"Origin\"=1 AND \"Reference\"='ترحيل PLAN-78' AND \"DocumentFileId\" IS NULL " +
            $"AND \"GivenAt\"='{given:yyyy-MM-dd HH:mm:ss}+00' AND \"Purpose\"='فحص دوري' AND \"ExpiresAt\"='2027-05-01 07:30:00+00' AND \"WithdrawnAt\" IS NULL"));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, Consents(withdrawn) + " AND \"WithdrawnAt\"='2026-09-01 08:00:00+00' AND \"ExpiresAt\" IS NULL"));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, Consents(otherAgency) + $" AND \"TenantId\"='{Other:D}'"));
        foreach (var none in new[] { noPurpose, noTime, blank })
            Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, Consents(none)));
        Assert.Equal("2|true|-|-", await Pol047Pg.ScalarAsync<string>(admin,
            $"SELECT \"Status\" || '|' || \"IssuedBeforeGovernance\"::text || '|' || coalesce(\"CommitteeId\"::text,'-') || '|' || coalesce(\"DecidedBy\"::text,'-') " +
            $"FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}'"));
        // The four old columns stay (the previous release reads them), and forced row security is back on every table the steps touched.
        Assert.Equal(4L, await Pol047Pg.ScalarAsync<long>(admin,
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'MedicalRecords' AND column_name LIKE 'Consent%'"));
        foreach (var table in new[] { "MedicalRecords", "MedicalConsents", "MedicalCommitteeReports", "EmergencyOverrides", "MedicalCommitteeAttendance" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);

        var picture = "SELECT (SELECT string_agg(\"MedicalRecordId\"::text || ':' || \"Origin\", ',' ORDER BY \"MedicalRecordId\") FROM \"MedicalConsents\") || '#' || " +
                      "(SELECT string_agg(\"Id\"::text || ':' || \"Status\" || ':' || \"UpdatedAt\"::text, ',' ORDER BY \"Id\") FROM \"MedicalCommitteeReports\")";
        var before = await Pol047Pg.ScalarAsync<string>(admin, picture);
        await Pol047Pg.ExecAsync(owner, TBH078_Consents.DataStep);
        await Pol047Pg.ExecAsync(owner, TBH078_Committee.DataStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, picture));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, "SELECT relforcerowsecurity FROM pg_class WHERE oid = '\"MedicalConsents\"'::regclass"));
    }

    private static ServiceProvider HealthProvider(string app)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITenantContext>(new Msg040FixedTenant(Agency));
        services.AddDbContext<HealthDbContext>((sp, o) => o.UseNpgsql(app).AddInterceptors(
            new TenantIdStampInterceptor(sp.GetRequiredService<ITenantContext>()),
            new NpgsqlTenantSessionInterceptor(sp.GetRequiredService<ITenantContext>())));
        services.AddMassTransit(x =>
        {
            x.AddEntityFrameworkOutbox<HealthDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox(b => b.DisableDeliveryService());
            });
            x.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
        });
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddScoped<MedicalCommitteeDecisionService>();
        return services.BuildServiceProvider();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_approval_twice_at_once_stages_one_message_and_a_member_votes_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync<HealthDbContext>("hlt", o => new HealthDbContext(o));
        await using var provider = HealthProvider(app);
        var maker = Guid.NewGuid();
        var members = new[] { maker, Guid.NewGuid(), Guid.NewGuid() };
        Guid report;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HealthDbContext>();
            var record = new MedicalRecord { TenantId = Agency, EmployeeId = Guid.NewGuid() };
            db.MedicalRecords.Add(record);
            db.MedicalConsents.Add(HealthPrivacyRules.NewConsent(record, "متابعة", new DateOnly(2028, 3, 10), Guid.NewGuid(), null, "a", Now.UtcDateTime.AddDays(-1),
                TimeZoneInfo.FindSystemTimeZoneById("Asia/Damascus")));
            var committee = new MedicalCommittee { TenantId = Agency, Name = "لجنة", FormedAt = Now.UtcDateTime.AddDays(-10) };
            db.MedicalCommittees.Add(committee);
            var rows = members.Select((u, i) => new MedicalCommitteeMember
            {
                TenantId = Agency,
                CommitteeId = committee.Id,
                UserId = u,
                IsChair = i == 0,
                FirstDay = new DateOnly(2027, 1, 1),
                ConfirmedAt = Now.UtcDateTime.AddDays(-9),
                RequestedAt = Now.UtcDateTime.AddDays(-9)
            }).ToList();
            db.MedicalCommitteeMembers.AddRange(rows);
            var draft = new MedicalCommitteeReport
            {
                TenantId = Agency,
                MedicalRecordId = record.Id,
                CommitteeId = committee.Id,
                MakerId = maker,
                CommitteeDate = new DateOnly(2027, 3, 10),
                Findings = "نتائج سريرية",
                Recommendation = MedicalCommitteeRecommendation.LimitedDuties,
                DutyFirstDay = new DateOnly(2027, 3, 17),
                Status = MedicalCommitteeReportStatus.QuorumReached
            };
            db.MedicalCommitteeReports.Add(draft);
            db.MedicalCommitteeAttendance.AddRange(rows.Select(m => new MedicalCommitteeAttendance
            {
                TenantId = Agency,
                ReportId = draft.Id,
                MemberId = m.Id,
                UserId = m.UserId,
                VotesFor = true,
                RecordedAt = Now.UtcDateTime
            }));
            await db.SaveChangesAsync();
            report = draft.Id;
        }

        var director = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<MedicalCommitteeDecisionService>().ApproveAsync(report, director, "director");
        }));
        Assert.Single(results, r => r is null);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"OutboxMessage\" WHERE \"MessageType\" LIKE '%IMedicalDecisionIssued%'"));
        Assert.DoesNotContain("نتائج سريرية", await Pol047Pg.ScalarAsync<string>(admin, "SELECT string_agg(\"Body\", '') FROM \"OutboxMessage\""));
        Assert.Equal(2, await Pol047Pg.ScalarAsync<int>(admin, $"SELECT \"Status\" FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}'"));

        // Two votes of one member at once on a draft: the unique index lets one in.
        Guid second;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HealthDbContext>();
            var original = await db.MedicalCommitteeReports.AsNoTracking().SingleAsync(r => r.Id == report);
            var next = new MedicalCommitteeReport
            {
                TenantId = Agency,
                MedicalRecordId = original.MedicalRecordId,
                CommitteeId = original.CommitteeId,
                MakerId = maker,
                CommitteeDate = original.CommitteeDate,
                Findings = "نتائج",
                Recommendation = MedicalCommitteeRecommendation.Other
            };
            db.MedicalCommitteeReports.Add(next);
            await db.SaveChangesAsync();
            second = next.Id;
        }

        var member = await Pol047Pg.ScalarAsync<Guid>(admin, $"SELECT \"Id\" FROM \"MedicalCommitteeMembers\" WHERE \"UserId\"='{members[1]:D}'");
        var votes = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => RefusedAsync(async () =>
        {
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HealthDbContext>();
            db.MedicalCommitteeAttendance.Add(new MedicalCommitteeAttendance
            {
                TenantId = Agency,
                ReportId = second,
                MemberId = member,
                UserId = members[1],
                VotesFor = i == 0,
                RecordedAt = Now.UtcDateTime
            });
            await db.SaveChangesAsync();
        })));
        Assert.Single(votes, refused => refused);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"SELECT count(*) FROM \"MedicalCommitteeAttendance\" WHERE \"ReportId\"='{second:D}'"));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ Payroll

    private static PayrollDbContext Pay(string app) => new(AppOptions<PayrollDbContext>(app), new Msg040FixedTenant(Agency));

    private static MedicalCompensationService Compensation(PayrollDbContext db) =>
        new(db, new FixedClock(Now), NullLogger<MedicalCompensationService>.Instance);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_compensation_decision_delivered_twice_and_at_once_opens_one_request_and_an_approval_twice_at_once_writes_one_adjustment()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync<PayrollDbContext>("pay", o => new PayrollDbContext(o));
        var employee = Guid.NewGuid();
        var decision = Guid.NewGuid();
        var message = Issued(employee, decision, "COMPENSATION", 125000.25m, "المادة 12");

        var opened = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => RefusedAsync(async () =>
        {
            await using var db = Pay(app);
            await Compensation(db).OpenAsync(message, null, default);
        })));
        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.OpenOutcome.Duplicate, await Compensation(db).OpenAsync(message, null, default));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"SELECT count(*) FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{decision:D}'"));
        Assert.True(opened.Count(r => r) <= 1);

        // No amount, or no reference → nothing written.
        await using (var db = Pay(app))
        {
            Assert.Equal(MedicalCompensationService.OpenOutcome.Invalid, await Compensation(db).OpenAsync(Issued(employee, Guid.NewGuid(), "COMPENSATION", 0m, "م"), null, default));
            Assert.Equal(MedicalCompensationService.OpenOutcome.Invalid, await Compensation(db).OpenAsync(Issued(employee, Guid.NewGuid(), "COMPENSATION", 10m, " "), null, default));
        }

        var request = await Pol047Pg.ScalarAsync<Guid>(admin, $"SELECT \"Id\" FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{decision:D}'");
        var approvals = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Pay(app);
            return await Compensation(db).ApproveAsync(request, Guid.NewGuid(), "approver");
        }));
        Assert.Single(approvals, a => a is null);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin,
            $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}' AND \"Amount\"=125000.25 AND \"ApprovalStatus\"='Approved' AND \"Origin\"='System' " +
            $"AND \"AdjustmentReason\"='تعويض طبي — المادة 12 — MedicalDecision-{decision:D}' AND \"ApprovedBy\" IS NOT NULL"));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_revision_cancels_a_pending_request_rejects_a_free_adjustment_marks_a_held_one_and_comes_first_without_opening_a_door()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync<PayrollDbContext>("payrev", o => new PayrollDbContext(o));
        async Task<(Guid Employee, Guid Decision, Guid Request)> OpenAsync(bool approve)
        {
            var employee = Guid.NewGuid();
            var decision = Guid.NewGuid();
            await using var db = Pay(app);
            await Compensation(db).OpenAsync(Issued(employee, decision, "COMPENSATION", 500m, "المادة 12"), null, default);
            var request = await Pol047Pg.ScalarAsync<Guid>(admin, $"SELECT \"Id\" FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{decision:D}'");
            if (approve)
            {
                await using var approver = Pay(app);
                Assert.Null(await Compensation(approver).ApproveAsync(request, Guid.NewGuid(), "approver"));
            }

            return (employee, decision, request);
        }

        Task<string> State(Guid request) => Pol047Pg.ScalarAsync<string>(admin,
            "SELECT r.\"Status\" || '|' || r.\"NeedsDecision\"::text || '|' || coalesce(a.\"ApprovalStatus\", '-') || '|' || coalesce(a.\"DecisionNote\", '-') " +
            $"FROM \"MedicalCompensationRequests\" r LEFT JOIN \"PayrollAdjustments\" a ON a.\"Id\" = r.\"AdjustmentId\" WHERE r.\"Id\"='{request:D}'");

        // Pending → cancelled.
        var pending = await OpenAsync(approve: false);
        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.RevisionOutcome.RequestCancelled,
                await Compensation(db).ApplyRevisionAsync(Revised(pending.Employee, pending.Decision, "COMPENSATION"), null, default));
        Assert.Equal("3|false|-|-", await State(pending.Request));

        // Approved, its adjustment held by no run → the request cancelled and the adjustment rejected with the revision's note.
        var free = await OpenAsync(approve: true);
        var revision = Guid.NewGuid();
        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.RevisionOutcome.RequestAndAdjustmentCancelled,
                await Compensation(db).ApplyRevisionAsync(Revised(free.Employee, free.Decision, "COMPENSATION", revision), null, default));
        Assert.Equal($"3|false|Rejected|عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية — MedicalDecision-{revision:D}", await State(free.Request));

        // Approved, its adjustment held by a run → the request marked for a person, the adjustment untouched.
        var held = await OpenAsync(approve: true);
        var run = Guid.NewGuid();
        await using (var db = Pay(app))
        {
            db.PayrollRuns.Add(new PayrollRun
            {
                Id = run,
                TenantId = Agency,
                PeriodStart = new DateTime(2033, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodEnd = new DateTime(2033, 1, 31, 0, 0, 0, DateTimeKind.Utc),
                RunDate = Now.UtcDateTime,
                RunType = PayrollRunType.Regular
            });
            await db.SaveChangesAsync();
            var adjustment = await db.PayrollAdjustments.SingleAsync(a => a.EmployeeId == held.Employee);
            adjustment.PayrollRunId = run;
            await db.SaveChangesAsync();
        }

        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.RevisionOutcome.MarkedForAPerson,
                await Compensation(db).ApplyRevisionAsync(Revised(held.Employee, held.Decision, "COMPENSATION"), null, default));
        Assert.Equal("1|true|Approved|-", await State(held.Request));

        // A revision before its original: a cancelled request holds the decision's place, and the late decision opens nothing.
        var employee = Guid.NewGuid();
        var early = Guid.NewGuid();
        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.RevisionOutcome.PlaceholderWritten,
                await Compensation(db).ApplyRevisionAsync(Revised(employee, early, "COMPENSATION"), null, default));
        await using (var db = Pay(app))
            Assert.Equal(MedicalCompensationService.OpenOutcome.Duplicate,
                await Compensation(db).OpenAsync(Issued(employee, early, "COMPENSATION", 500m, "المادة 12"), null, default));
        Assert.Equal("3", await Pol047Pg.ScalarAsync<string>(admin, $"SELECT string_agg(\"Status\"::text, ',') FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{early:D}'"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}'"));
    }

    // -------------------------------------------------------------------------------------------------------------------------- HR.Movements

    private static MovementsDbContext Mov(string app) => new(AppOptions<MovementsDbContext>(app), new Msg040FixedTenant(Agency));

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_duty_decision_at_once_opens_one_request_an_approval_and_a_revision_at_once_one_wins_and_a_revision_first_holds_the_place()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync<MovementsDbContext>("mov", o => new MovementsDbContext(o));
        var employee = Guid.NewGuid();
        var decision = Guid.NewGuid();
        var message = Issued(employee, decision, "LIMITED_DUTIES");
        var opened = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => RefusedAsync(async () =>
        {
            await using var db = Mov(app);
            await new MedicalDutyAdjustmentConsumer(db, NullLogger<MedicalDutyAdjustmentConsumer>.Instance).Consume(Context(message));
        })));
        await using (var db = Mov(app))
            await new MedicalDutyAdjustmentConsumer(db, NullLogger<MedicalDutyAdjustmentConsumer>.Instance).Consume(Context(message));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"SELECT count(*) FROM \"MedicalDutyAdjustmentRequests\" WHERE \"DecisionId\"='{decision:D}' AND \"Status\"=0"));
        Assert.True(opened.Count(r => r) <= 1);

        // The movements office's approval and a revision on the same pending request at once: one save wins, the other is refused.
        var request = await Pol047Pg.ScalarAsync<Guid>(admin, $"SELECT \"Id\" FROM \"MedicalDutyAdjustmentRequests\" WHERE \"DecisionId\"='{decision:D}'");
        await using var office = Mov(app);
        await using var revisor = Mov(app);
        var forOffice = await office.MedicalDutyAdjustmentRequests.SingleAsync(r => r.Id == request);
        var forRevision = await revisor.MedicalDutyAdjustmentRequests.SingleAsync(r => r.Id == request);
        Assert.Null(MedicalDutyAdjustmentRules.Decide(forOffice, approve: true, null, Guid.NewGuid(), "office", Now.UtcDateTime));
        Assert.True(MedicalDutyAdjustmentRules.ApplyRevision(forRevision, Guid.NewGuid()));
        var saves = await Task.WhenAll(
            RefusedAsync(() => office.SaveChangesAsync()),
            RefusedAsync(() => revisor.SaveChangesAsync()));
        Assert.Single(saves, refused => refused);
        var status = await Pol047Pg.ScalarAsync<int>(admin, $"SELECT \"Status\" FROM \"MedicalDutyAdjustmentRequests\" WHERE \"Id\"='{request:D}'");
        Assert.Contains(status, new[] { (int)MedicalDutyAdjustmentStatus.Approved, (int)MedicalDutyAdjustmentStatus.Cancelled });
        if (status == (int)MedicalDutyAdjustmentStatus.Approved)
        {
            // The revision's consumer retries and finds it accepted: it marks it for a person.
            await using var db = Mov(app);
            await new MovementsRevisedConsumer(db, NullLogger<MovementsRevisedConsumer>.Instance).Consume(Context(Revised(employee, decision, "LIMITED_DUTIES")));
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT \"NeedsDecision\" FROM \"MedicalDutyAdjustmentRequests\" WHERE \"Id\"='{request:D}'"));
        }

        // A revision before its original: a cancelled request holds the decision's place, and the late decision opens nothing.
        var early = Guid.NewGuid();
        await using (var db = Mov(app))
            await new MovementsRevisedConsumer(db, NullLogger<MovementsRevisedConsumer>.Instance).Consume(Context(Revised(employee, early, "DESK_WORK")));
        await using (var db = Mov(app))
            await new MedicalDutyAdjustmentConsumer(db, NullLogger<MedicalDutyAdjustmentConsumer>.Instance).Consume(Context(Issued(employee, early, "DESK_WORK")));
        Assert.Equal("3", await Pol047Pg.ScalarAsync<string>(admin, $"SELECT string_agg(\"Status\"::text, ',') FROM \"MedicalDutyAdjustmentRequests\" WHERE \"DecisionId\"='{early:D}'"));
    }
}
