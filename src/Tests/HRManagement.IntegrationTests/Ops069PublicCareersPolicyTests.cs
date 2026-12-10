using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Infrastructure.Data;
using HR.Core.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-7, D-69-2) on PostgreSQL as a real application role (NOSUPERUSER NOBYPASSRLS, owner of nothing) under TEN-002C's forced
/// row security, with HR.Core's migration OPS069_PublicCareersRead: with no agency in the session (the careers portal's public scope)
/// the role reads the published postings, competitions, lines, unit names and results of agencies A and B, and nothing else — not
/// an unpublished or a closed posting, not a draft requisition, not a candidate, an application or an exam record; a write is
/// refused. Inside an agency the role reads its own rows only: the public read applies only in the public scope. The policy admits exactly the postings the product's own rule shows on their page
/// (<see cref="PublicCareersController.ShownOnItsPage"/>). EF's public reads (<c>ForPublicCareers</c> inside the public scope) see the
/// same.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069PublicCareersPolicyTests(PostgreSqlFixture fixture)
{
    private static readonly Guid AgencyA = Guid.Parse("a0000001-0000-4000-8000-000000006971");
    private static readonly Guid AgencyB = Guid.Parse("b0000002-0000-4000-8000-000000006972");

    private sealed record AgencyRows(
        Guid PublishedPosting, Guid PublishedRequisition, Guid UnpublishedPosting, Guid ClosedPosting, Guid ClosedRequisition,
        Guid DraftRequisition, Guid PastClosingPosting, Guid Competition, Guid Line, Guid LineUnit, Guid OtherUnit, Guid Version,
        Guid Result, Guid DraftCompetition, Guid Citizen, Guid Application, Guid ExamCandidate);

    private static async Task<AgencyRows> SeedAgencyAsync(string admin, Guid tenant, string code)
    {
        await using var db = Pol047Pg.AdminContext(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (!await db.Tenants.AnyAsync(t => t.Id == tenant))
            db.Tenants.Add(new Tenant { Id = tenant, Code = code, NameAr = code, NameEn = code, IsActive = true });

        await HR.Core.Infrastructure.Data.LegislationRegisterSeeder.SeedAsync(db);
        var position = await Hcm026PostgresFixture.SeedVacantPositionAsync(db, tenant);
        var otherUnit = position.OrgUnitId;

        var published = Hcm026PostgresFixture.NewRequisition(tenant, position.Id, RequisitionStatus.Published);
        var closed = Hcm026PostgresFixture.NewRequisition(tenant, (await Hcm026PostgresFixture.SeedVacantPositionAsync(db, tenant)).Id, RequisitionStatus.Closed);
        var draft = Hcm026PostgresFixture.NewRequisition(tenant, (await Hcm026PostgresFixture.SeedVacantPositionAsync(db, tenant)).Id, RequisitionStatus.Draft);
        db.RecruitmentRequisitions.AddRange(published, closed, draft);

        var publishedPosting = new PublicJobPosting { TenantId = tenant, Title = "منشور", IsPublished = true, RequisitionId = published.Id, ClosingDate = today.AddDays(10) };
        var unpublishedPosting = new PublicJobPosting { TenantId = tenant, Title = "غير منشور", IsPublished = false, ClosingDate = today.AddDays(10) };
        var closedPosting = new PublicJobPosting { TenantId = tenant, Title = "مغلق", IsPublished = false, RequisitionId = closed.Id, ClosingDate = today.AddDays(10) };
        var pastClosing = new PublicJobPosting { TenantId = tenant, Title = "انتهى موعده", IsPublished = false, ClosingDate = today.AddDays(-2) };
        db.PublicJobPostings.AddRange(publishedPosting, unpublishedPosting, closedPosting, pastClosing);

        var lineUnit = new OrgUnit { TenantId = tenant, Code = "LINE-" + code, NameAr = "وحدة السطر", NameEn = "Line unit" };
        db.OrgUnits.Add(lineUnit);
        var competition = new RecruitmentCompetition
        {
            TenantId = tenant,
            Number = "CMP-" + code,
            Title = "مسابقة " + code,
            LegalSourceId = HRManagement.SharedKernel.Legal.Syr001LegislationIds.Law50_2004,
            Status = RecruitmentCompetitionStatus.ResultsPublished,
            AnnouncedAt = DateTime.UtcNow.AddDays(-20),
            ApplicationClosingDate = today.AddDays(-10),
            PublishingChannel = RecruitmentPublishingChannel.PublicOnly,
            ObjectionWindowDays = 7,
            ReserveValidityMonths = 6,
            MaxLinesPerCandidate = 2,
            PassMark = 50,
            ReconcileThreshold = 10
        };
        var draftCompetition = new RecruitmentCompetition
        {
            TenantId = tenant,
            Number = "CMP-D-" + code,
            Title = "مسودة " + code,
            LegalSourceId = HRManagement.SharedKernel.Legal.Syr001LegislationIds.Law50_2004,
            Status = RecruitmentCompetitionStatus.Draft,
            ApplicationClosingDate = today.AddDays(30),
            ObjectionWindowDays = 7,
            ReserveValidityMonths = 6,
            MaxLinesPerCandidate = 2,
            PassMark = 50,
            ReconcileThreshold = 10
        };
        db.RecruitmentCompetitions.AddRange(competition, draftCompetition);
        var line = new CompetitionLine { TenantId = tenant, CompetitionId = competition.Id, LineNo = 1, Title = "سطر", GradeCode = "G5", OrgUnitId = lineUnit.Id, RequiredCount = 1 };
        db.CompetitionLines.Add(line);

        var application = new RecruitmentApplication
        {
            TenantId = tenant,
            ApplicantFullName = "متقدم " + code,
            AppliedPosition = "محلل",
            RequisitionId = published.Id,
            IntakeChannel = RecruitmentIntakeChannel.Public,
            Status = RecruitmentApplicationStatus.Submitted,
            AppliedAt = DateTime.UtcNow
        };
        db.RecruitmentApplications.Add(application);
        var citizen = new CitizenApplication
        {
            TenantId = tenant,
            PublicJobPostingId = publishedPosting.Id,
            RequisitionId = published.Id,
            PromotedRecruitmentApplicationId = application.Id,
            ReferenceNumber = $"CA-{Guid.NewGuid():N}"[..15],
            FullName = "متقدم " + code,
            NationalId = Guid.NewGuid().ToString("N")[..11],
            Status = CitizenApplicationStatus.Received,
            SubmittedAt = DateTime.UtcNow
        };
        db.CitizenApplications.Add(citizen);
        var session = new ExamSession { TenantId = tenant, CompetitionId = competition.Id, Type = ExamSessionType.Written, Title = "كتابي", ScheduledAt = DateTime.UtcNow, Venue = "قاعة", Capacity = 10, MaxScore = 100 };
        db.ExamSessions.Add(session);
        var exam = new ExamCandidate { TenantId = tenant, ExamSessionId = session.Id, CompetitionId = competition.Id, ExamType = ExamSessionType.Written, RecruitmentApplicationId = application.Id, ExamNumber = "EX-" + code, SeatNumber = 1 };
        db.ExamCandidates.Add(exam);
        await db.SaveChangesAsync();

        var version = new CompetitionResultVersion { TenantId = tenant, CompetitionId = competition.Id, VersionNo = 1, Status = CompetitionResultVersionStatus.Published, ComputedAt = DateTime.UtcNow, PublishedAt = DateTime.UtcNow };
        db.CompetitionResultVersions.Add(version);
        await db.SaveChangesAsync();
        var result = new CompetitionResult { TenantId = tenant, ResultVersionId = version.Id, RecruitmentApplicationId = application.Id, ExamNumber = "EX-" + code, Outcome = CompetitionResultOutcome.Passed };
        db.CompetitionResults.Add(result);
        competition.CurrentResultVersionId = version.Id;
        await db.SaveChangesAsync();

        return new AgencyRows(publishedPosting.Id, published.Id, unpublishedPosting.Id, closedPosting.Id, closed.Id, draft.Id, pastClosing.Id,
            competition.Id, line.Id, lineUnit.Id, otherUnit, version.Id, result.Id, draftCompetition.Id, citizen.Id, application.Id, exam.Id);
    }

    private static async Task<HashSet<Guid>> IdsAsync(string connection, string table)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"""SELECT "Id" FROM "{table}" """, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var ids = new HashSet<Guid>();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return ids;
    }

    private async Task<(string Admin, string App, AgencyRows A, AgencyRows B)> PrepareAsync(string name)
    {
        // The migration (OPS069_PublicCareersRead) creates the policies as the tables' owner; TEN-002C hardens; PLAN-48's national read.
        var admin = await Pol047Pg.MigratedAsync(fixture, name);
        var a = await SeedAgencyAsync(admin, AgencyA, "O69CA");
        var b = await SeedAgencyAsync(admin, AgencyB, "O69CB");
        var app = await Pol047Pg.ForcedAppAsync(fixture, admin);
        await Pol047Pg.ApplyNationalSharedReadAsync(admin);
        return (admin, app, a, b);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task With_no_agency_the_application_role_reads_only_what_careers_publishes_and_writes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app, a, b) = await PrepareAsync("o69car");
        Assert.Empty(await ScalarProblemsAsync(admin));

        // The published posting of each agency; never one that was not published (the legacy one past its closing date that was
        // never published stays hidden: PLAN-69 review).
        Assert.Equal(new HashSet<Guid> { a.PublishedPosting, b.PublishedPosting }, await IdsAsync(app, "PublicJobPostings"));
        Assert.Equal(new HashSet<Guid> { a.PublishedRequisition, b.PublishedRequisition }, await IdsAsync(app, "RecruitmentRequisitions"));
        Assert.Equal(new HashSet<Guid> { a.Competition, b.Competition }, await IdsAsync(app, "RecruitmentCompetitions"));
        Assert.Equal(new HashSet<Guid> { a.Line, b.Line }, await IdsAsync(app, "CompetitionLines"));
        Assert.Equal(new HashSet<Guid> { a.LineUnit, b.LineUnit }, await IdsAsync(app, "OrgUnits"));
        Assert.Equal(new HashSet<Guid> { a.Version, b.Version }, await IdsAsync(app, "CompetitionResultVersions"));
        Assert.Equal(new HashSet<Guid> { a.Result, b.Result }, await IdsAsync(app, "CompetitionResults"));

        // Nothing about a candidate, and nothing else of an agency.
        foreach (var table in new[] { "CitizenApplications", "RecruitmentApplications", "ExamCandidates", "ExamSessions", "FundedPositions", "Employees", "CandidateOtpChallenges" })
            Assert.Empty(await IdsAsync(app, table));

        // A write in the public scope: an insert is refused by tenant_isolation's WITH CHECK, an update or a delete reaches no row.
        var insert = await Assert.ThrowsAsync<PostgresException>(() => Pol047Pg.ExecAsync(app,
            $"""INSERT INTO "PublicJobPostings" ("Id", "TenantId", "Title", "Description", "Entity", "Location", "Requirements", "IsPublished", "CreatedAt", "UpdatedAt") VALUES ('{Guid.NewGuid()}', '{AgencyA}', 'x', '', '', '', '', true, now(), now())"""));
        Assert.Equal("42501", insert.SqlState);
        Assert.Equal(0L, await AffectedAsync(app, $"""UPDATE "PublicJobPostings" SET "Title" = 'changed' WHERE "Id" = '{a.PublishedPosting}'"""));
        Assert.Equal(0L, await AffectedAsync(app, $"""DELETE FROM "CompetitionResults" WHERE "Id" = '{b.Result}'"""));
        Assert.Equal("منشور", await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "Title" FROM "PublicJobPostings" WHERE "Id" = '{a.PublishedPosting}'"""));

        // Inside agency A the role sees A's own rows (tenant_isolation) as before, no candidate row of B, and none of B's published
        // rows either: the public read applies only in the public scope (no agency in the session).
        var postingsInA = await IdsInAgencyAsync(app, AgencyA, "PublicJobPostings");
        Assert.Contains(a.UnpublishedPosting, postingsInA);
        Assert.DoesNotContain(b.PublishedPosting, postingsInA);
        Assert.DoesNotContain(b.Competition, await IdsInAgencyAsync(app, AgencyA, "RecruitmentCompetitions"));
        Assert.DoesNotContain(b.Result, await IdsInAgencyAsync(app, AgencyA, "CompetitionResults"));
        Assert.DoesNotContain(b.Citizen, await IdsInAgencyAsync(app, AgencyA, "CitizenApplications"));
        NpgsqlConnection.ClearAllPools();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_policy_admits_exactly_the_postings_the_product_shows_on_their_page_and_EFs_public_read_sees_them()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app, a, b) = await PrepareAsync("o69cmp");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // The product's rule, evaluated by the owner over every posting.
        HashSet<Guid> shown;
        await using (var db = Pol047Pg.AdminContext(admin))
        {
            var all = await db.PublicJobPostings.IgnoreQueryFilters().Include(p => p.Requisition).AsNoTracking().ToListAsync();
            Assert.True(all.Count >= 8);
            shown = all.Where(p => PublicCareersController.ShownOnItsPage(p, today)).Select(p => p.Id).ToHashSet();
        }

        Assert.Equal(shown, await IdsAsync(app, "PublicJobPostings"));

        // EF's public read (the portal's query shape) inside the declared public scope, as the application role with the test stacks'
        // setting (a command without an agency outside the public scope would throw): the same postings; inside agency A, A's.
        await using var provider = Pol047Pg.AppProvider(app, new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [HRManagement.ServiceDefaults.Tenancy.TenantSession.ThrowOnMissingTenantKey] = "true" })
            .Build());
        HashSet<Guid> efPublic;
        using (TenantIdFlow.EnterPublicScope())
        {
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();
            efPublic = (await db.PublicJobPostings.ForPublicCareers().Include(p => p.Requisition).AsNoTracking().ToListAsync())
                .Select(p => p.Id).ToHashSet();
        }

        Assert.Equal(shown, efPublic);
        Assert.Contains(a.PublishedPosting, efPublic);
        Assert.Contains(b.PublishedPosting, efPublic);
        Assert.DoesNotContain(a.UnpublishedPosting, efPublic);
        Assert.DoesNotContain(b.ClosedPosting, efPublic);
        NpgsqlConnection.ClearAllPools();
    }

    private static async Task<long> AffectedAsync(string connection, string sql)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<HashSet<Guid>> IdsInAgencyAsync(string connection, Guid tenant, string table)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteScalarAsync();
        }

        await using var cmd = new NpgsqlCommand($"""SELECT "Id" FROM "{table}" """, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var ids = new HashSet<Guid>();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return ids;
    }

    /// <summary>The policy's own check (the bootstrap's verification): no listed table without it, no other table with it.</summary>
    private static async Task<List<string>> ScalarProblemsAsync(string admin)
    {
        await using var conn = new NpgsqlConnection(admin);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(TenantRlsMigrationHelper.VerifyPublicCareersReadSql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var problems = new List<string>();
        while (await reader.ReadAsync())
            problems.Add(reader.GetString(0));
        return problems;
    }
}
