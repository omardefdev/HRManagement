using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Seeding;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Infrastructure.Services.MasterData;
using HR.Core.Infrastructure.Services.Recruitment;
using HR.Core.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Seeding;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-5, P-6, P-9) on PostgreSQL as HR.Core's application role, two agencies in one database: what the pickers' lists answer a central
/// user, a branch's and a service; the server's check over the same rows, where another agency's value is like nobody's; and the reference's
/// page, whose first own code of an agency brings the national ones in one transaction or not at all.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Ux085CorePostgresTests(PostgreSqlFixture postgres)
{
    private static readonly Guid National = TenantDefaults.DefaultTenantId;
    private static readonly Guid Agency = Guid.Parse("85000000-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("85000000-0000-4000-8000-0000000000b1");
    private static readonly DateOnly Day = new(2026, 3, 1);

    private static OrgUnit Unit(Guid tenant, string code, OrgUnit? parent = null)
    {
        var unit = new OrgUnit { TenantId = tenant, Code = "U85-" + code, NameAr = "وحدة " + code, ParentId = parent?.Id };
        unit.MaterializedPath = $"{parent?.MaterializedPath ?? "/"}{unit.Id:D}/";
        return unit;
    }

    private static Employee Person(Guid tenant, string name, EmploymentStatus status, OrgUnit unit) => new()
    {
        TenantId = tenant,
        NationalId = Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
        FirstName = name,
        LastName = "الاختبار",
        FullName = name + " الاختبار",
        BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        CurrentStatus = status,
        PrimaryOrgUnitId = unit.Id
    };

    private static ReferenceCatalogEntry Code(Guid tenant, CatalogKind kind, string code, string name, DateOnly? lastDay = null) => new()
    {
        TenantId = tenant,
        CatalogKind = kind,
        Code = code,
        NameAr = name,
        IsActive = true,
        ValidTo = lastDay?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        SourceAuthority = tenant == National ? SeedPackIds.NationalMdmSyria : null
    };

    private static ClaimsPrincipal Central => Caller(HrManagementRoles.HrCore);

    /// <summary>A service's own login: its client and the lookup's scope, no role, no unit and no employee.</summary>
    private static ClaimsPrincipal Service => new(new ClaimsIdentity(
        [new Claim("azp", ServiceClientIds.HrMovements), new Claim("scope", ServiceScopes.HrCoreLookup)], "test"));

    private static ClaimsPrincipal Caller(string role, Guid? unit = null) => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role),
            .. unit is { } id ? [new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, id.ToString("D"))] : Array.Empty<Claim>()
        ], "test"));

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    private LookupApiController Lists(HRCoreDbContext db, ClaimsPrincipal caller)
    {
        var reference = new ReferenceDataProvider(db);
        return new LookupApiController(
            db, new OrgScopeService(db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions()))), _cache,
            new ConfigurationBuilder().Build(), new Tenant(TenantIdFlow.Get()), reference, new EstablishmentReferenceValidator(reference))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = caller } }
        };
    }

    private sealed class Tenant(Guid? id) : ITenantContext
    {
        public Guid? TenantId => id;
        public bool IsPlatformOperator => false;
        public bool IsPlatformImpersonating => false;
        public Guid RequireTenantId() => id!.Value;
    }

    private static ServiceRegimeValidator Regimes(HRCoreDbContext db) => new(db, new RecruitmentLegalSourceValidator(new LegislationRegisterProvider(db)));

    private static T Ok<T>(ActionResult<T> result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    [SkippableFact]
    public async Task The_lists_answer_a_central_user_a_branchs_and_a_service_and_hold_nothing_of_another_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var core = await Ux085Pg<HRCoreDbContext>.StartAsync(postgres, "lists", nationalReference: true);
        var (root, foreignRoot) = (Unit(Agency, "R"), Unit(Other, "X"));
        var (east, west) = (Unit(Agency, "E", root), Unit(Agency, "W", root));
        var office = Unit(Agency, "E1", east);
        var (here, left, far, foreign) = (Person(Agency, "حاضر", EmploymentStatus.Active, office), Person(Agency, "مغادر", EmploymentStatus.Retired, office),
            Person(Agency, "بعيد", EmploymentStatus.Active, west), Person(Other, "غريب", EmploymentStatus.Active, foreignRoot));
        await core.SeedAsync(root, east, west, office, foreignRoot);
        await core.SeedAsync(here, left, far, foreign,
            new FundedPosition { TenantId = Agency, PositionCode = "P-E", OrgUnitId = office.Id, GradeCode = "G1", BudgetYear = 2026, Status = FundedPositionStatus.Vacant },
            new FundedPosition { TenantId = Agency, PositionCode = "P-W", OrgUnitId = west.Id, GradeCode = "G1", BudgetYear = 2026, Status = FundedPositionStatus.Frozen },
            new FundedPosition { TenantId = Other, PositionCode = "P-X", OrgUnitId = foreignRoot.Id, GradeCode = "G1", BudgetYear = 2026, Status = FundedPositionStatus.Vacant },
            Code(National, CatalogKind.Qualification, "BACH", "إجازة جامعية"), Code(National, CatalogKind.Qualification, "LAST", "آخر يوم", Day),
            Code(National, CatalogKind.Qualification, "PAST", "أمس", Day.AddDays(-1)));

        // People: who has left is marked, or not offered; a branch is offered its own; a service reads the agency it names and no other.
        foreach (var (caller, all, inService) in new[]
                 {
                     (Central, new[] { here, left, far }, new[] { here, far }),
                     (Caller(HrManagementRoles.BranchManager, east.Id), new[] { here, left }, new[] { here }),
                     (Service, new[] { here, left, far }, new[] { here, far })
                 })
        {
            var offered = Ok(await core.AsAsync(Agency, db => Lists(db, caller).SearchEmployees(null))).Items;
            Assert.Equal(all.Select(e => e.Id).Order(), offered.Select(i => i.Id).Order());
            Assert.Equal($"وحدة E1 — {LookupApiController.LeftService}", offered.Single(i => i.Id == left.Id).Sublabel);
            Assert.Equal(inService.Select(e => e.Id).Order(), Ok(await core.AsAsync(Agency, db => Lists(db, caller).SearchEmployees(null, inService: true))).Items.Select(i => i.Id).Order());
        }

        // Another agency's person, unit and position are not there, whatever asks.
        Assert.Empty(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetEmployeesByIds(new([foreign.Id]) { Fresh = true }))).Items);
        Assert.Empty(Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchOrgUnits(null, ofEmployee: foreign.Id))).Items);
        Assert.Empty(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetOrgUnitsByIds(new([foreignRoot.Id]) { Fresh = true }))).Items);
        Assert.Equal(["P-E", "P-W"], Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchFundedPositions(null))).Items.Select(p => p.Code));
        Assert.Equal(["P-E"], Ok(await core.AsAsync(Agency, db => Lists(db, Caller(HrManagementRoles.BranchManager, east.Id)).SearchFundedPositions(null))).Items.Select(p => p.Code));
        Assert.Contains(LookupApiController.FrozenPosition, Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchFundedPositions(null, west.Id))).Items).Sublabel!);

        // One unit for one employee, and what stands above it — the part of it the caller may see.
        var own = Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchOrgUnits(null, ofEmployee: here.Id))).Items);
        Assert.Equal((office.Id, "وحدة R / وحدة E"), (own.Id, own.Above));
        Assert.Equal("وحدة E", Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Caller(HrManagementRoles.BranchManager, east.Id)).SearchOrgUnits(null, ofEmployee: here.Id))).Items).Above);

        // After a transfer the cache may still name the old unit to a table; the check's fresh question does not.
        Assert.Equal(office.Id, Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetEmployeesByIds(new([here.Id])))).Items).OrgUnitId);
        await core.AsAsync(Agency, db => db.Employees.Where(e => e.Id == here.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.PrimaryOrgUnitId, west.Id)));
        Assert.Equal(west.Id, Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetEmployeesByIds(new([here.Id]) { Fresh = true }))).Items).OrgUnitId);
        Assert.Equal(west.Id, Assert.Single(Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchOrgUnits(null, ofEmployee: here.Id))).Items).Id);

        // The national codes of an agency that has none of its own, on their last day and the day after.
        Assert.Equal(["BACH", "LAST"], Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchReferenceData("Qualification", null, asOf: Day))).Items.Select(i => i.Code).Order());
        Assert.Equal(["BACH"], Ok(await core.AsAsync(Agency, db => Lists(db, Service).SearchReferenceData("Qualification", null, asOf: Day.AddDays(1)))).Items.Select(i => i.Code));
        Assert.False(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetReferenceDataByCode("Qualification", "PAST", asOf: Day, includeEnded: true))).InForce);
    }

    [SkippableFact]
    public async Task The_check_accepts_what_the_lists_offer_and_another_agencys_value_is_like_nobodys()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var core = await Ux085Pg<HRCoreDbContext>.StartAsync(postgres, "check", nationalReference: true);
        var (root, foreignRoot) = (Unit(Agency, "R"), Unit(Other, "X"));
        var branch = Unit(Agency, "B", root);
        var (here, left, foreign) = (Person(Agency, "حاضر", EmploymentStatus.Active, branch), Person(Agency, "مغادر", EmploymentStatus.Resigned, branch), Person(Other, "غريب", EmploymentStatus.Active, foreignRoot));
        await core.SeedAsync(root, branch, foreignRoot);
        await core.SeedAsync(here, left, foreign, Code(National, CatalogKind.Qualification, "BACH", "إجازة جامعية"),
            Code(National, CatalogKind.Qualification, "PAST", "أمس", Day.AddDays(-1)), Code(Other, CatalogKind.Grade, "G-X", "درجة الغير"));
        await using (var admin = Pol047Pg.AdminContext(core.Admin))
        {
            await LegislationRegisterSeeder.SeedAsync(admin);
            await ServiceRegimeSeeder.SeedAsync(admin, new LegislationRegisterProvider(admin));
        }

        await core.SeedAsync(new EmploymentRecord { TenantId = Agency, EmployeeId = here.Id, PositionTitle = "محاسب", StartDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), LegalRegimeId = "law50" });

        PickedQuestion Who(Guid id, bool inService = false) => new() { Lookup = HrLookupKind.Employee, Value = id.ToString("D"), InService = inService };
        PickedQuestion Where(Guid id, Guid? of = null) => new() { Lookup = HrLookupKind.OrgUnit, Value = id.ToString("D"), OfEmployee = of };
        PickedQuestion What(CatalogKind kind, string code) => new() { Reference = kind, Value = code, AsOf = Day };
        var expected = new (PickedQuestion Question, PickedVerdict Verdict)[]
        {
            (Who(here.Id, inService: true), PickedVerdict.Accepted), (Who(left.Id, inService: true), PickedVerdict.Left), (Who(left.Id), PickedVerdict.Accepted),
            (Who(foreign.Id), PickedVerdict.Missing), (Who(Guid.NewGuid()), PickedVerdict.Missing),
            (Where(branch.Id, here.Id), PickedVerdict.Accepted), (Where(root.Id, here.Id), PickedVerdict.NotOfEmployee), (Where(foreignRoot.Id), PickedVerdict.Missing),
            (What(CatalogKind.Qualification, "BACH"), PickedVerdict.Accepted), (What(CatalogKind.Qualification, "PAST"), PickedVerdict.Ended),
            (What(CatalogKind.Grade, "G-X"), PickedVerdict.Missing)
        };
        // One post's questions are asked together.
        var answers = await core.AsAsync(Agency, db => new HrCorePickedValues(db, new ReferenceDataProvider(db), Regimes(db)).AskAsync([.. expected.Select(e => e.Question)]));
        Assert.All(expected, e => Assert.Equal((e.Question, e.Verdict), (e.Question, answers[e.Question].Verdict)));

        // The regimes his present one allows, each with the rules' own condition.
        var offered = Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetRegimeTransitions(here.Id, Regimes(db)))).Items;
        Assert.NotEmpty(offered);
        foreach (var change in offered)
        {
            var question = new PickedQuestion { Lookup = HrLookupKind.RegimeTransition, Value = change.Id, OfEmployee = here.Id };
            var answer = (await core.AsAsync(Agency, db => new HrCorePickedValues(db, new ReferenceDataProvider(db), Regimes(db)).AskAsync([question])))[question];
            Assert.Equal(new PickedAnswer(PickedVerdict.Accepted, change.ConditionCode), answer);
        }

        Assert.Empty(Ok(await core.AsAsync(Agency, db => Lists(db, Service).GetRegimeTransitions(foreign.Id, Regimes(db)))).Items);
    }

    [SkippableFact]
    public async Task An_agencys_first_own_code_and_the_national_ones_are_written_together_or_not_at_all()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var core = await Ux085Pg<HRCoreDbContext>.StartAsync(postgres, "reference", nationalReference: true);
        var unit = Unit(Agency, "R");
        var person = Person(Agency, "موظف", EmploymentStatus.Active, unit);
        await core.SeedAsync(unit);
        await core.SeedAsync(person, Code(National, CatalogKind.Qualification, "BACH", "إجازة جامعية"), Code(National, CatalogKind.Qualification, "PAST", "أمس", Day.AddDays(-1)),
            Code(National, CatalogKind.Grade, "GR-01", "الدرجة الأولى"));
        Task<List<string>> OwnAsync() => core.AsAsync(Agency, db => db.ReferenceCatalogEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == Agency).OrderBy(e => e.Code).Select(e => e.Code).ToListAsync());

        // The save of the new code fails: nothing of the national ones stays behind, and the agency still reads the national list.
        await Pol047Pg.ExecAsync(core.Admin, """ALTER TABLE "ReferenceCatalogEntries" ADD CONSTRAINT ux085_no_dipl CHECK ("Code" <> 'DIPL')""");
        await Assert.ThrowsAnyAsync<Exception>(() => core.AsAsync(Agency, db => new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "DIPL", "دبلوم", null, null, null)));
        Assert.Empty(await OwnAsync());
        await Pol047Pg.ExecAsync(core.Admin, """ALTER TABLE "ReferenceCatalogEntries" DROP CONSTRAINT ux085_no_dipl""");

        Assert.Null((await core.AsAsync(Agency, db => new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "DIPL", "دبلوم", null, null, null))).Error);
        Assert.Equal(["BACH", "DIPL", "PAST"], await OwnAsync());
        Assert.Equal(["BACH", "DIPL"], Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchReferenceData("Qualification", null, asOf: Day))).Items.Select(i => i.Code).Order());
        // Another agency's list is the national one, as before.
        Assert.Equal(["BACH"], Ok(await core.AsAsync(Other, db => Lists(db, Central).SearchReferenceData("Qualification", null, asOf: Day))).Items.Select(i => i.Code));

        // A code that somebody carries is ended by its last day, not stopped; one that nobody defined is listed until the agency adds it.
        await core.SeedAsync(
            new Qualification { TenantId = Agency, EmployeeId = person.Id, QualificationCode = "DIPL", Title = "أ" },
            new Qualification { TenantId = Agency, EmployeeId = person.Id, QualificationCode = "Q-85", Title = "ب" });
        var code = await core.AsAsync(Agency, db => db.ReferenceCatalogEntries.AsNoTracking().SingleAsync(e => e.Code == "DIPL" && e.TenantId == Agency));
        Assert.False((await core.AsAsync(Agency, db => new ReferenceCatalogAdminService(db).DeactivateAsync(code.Id, null))).Success);
        Assert.Null((await core.AsAsync(Agency, db => new ReferenceCatalogAdminService(db).UpdateAsync(code.Id, "دبلوم", null, null, Day.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)))).Error);
        Assert.Equal(["BACH"], Ok(await core.AsAsync(Agency, db => Lists(db, Central).SearchReferenceData("Qualification", null, asOf: Day))).Items.Select(i => i.Code));
        Task<IReadOnlyList<UnreferencedQualificationCode>> ListAsync() => core.AsAsync(Agency, db => new UnreferencedQualificationCodeReport(db, new ReferenceDataProvider(db)).ListAsync());
        Assert.Equal([new UnreferencedQualificationCode("Q-85", 1, 0)], await ListAsync());
        Assert.Null((await core.AsAsync(Agency, db => new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "Q-85", "مؤهل", null, null, null))).Error);
        Assert.Empty(await ListAsync());
    }
}
