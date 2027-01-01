using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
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
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Moq;
using System.Security.Claims;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-5, P-6): HR.Core's lists as the pickers ask them, on the real controller over SQLite — and beside each, the server's check over the
/// same rows: what a list offers is accepted, what it leaves out is refused.
/// </summary>
public sealed class Ux085LookupTests : IAsyncLifetime
{
    private static readonly DateOnly Today = HRManagement.ServiceDefaults.Localization.HrLocalTime.DayOf(DateTime.UtcNow);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private HRCoreDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static ClaimsPrincipal User(string role, Guid? unit = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new(ClaimTypes.Role, role) };
        if (unit is { } id)
            claims.Add(new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, id.ToString("D")));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    private LookupApiController Controller(ClaimsPrincipal? user = null)
    {
        var referenceData = new ReferenceDataProvider(_db);
        return new LookupApiController(
            _db, new OrgScopeService(_db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions()))), _cache,
            new ConfigurationBuilder().Build(), Mock.Of<ITenantContext>(), referenceData, new EstablishmentReferenceValidator(referenceData))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user ?? User(HrManagementRoles.HrCore) } }
        };
    }

    private ServiceRegimeValidator Regimes() => new(_db, new RecruitmentLegalSourceValidator(new LegislationRegisterProvider(_db)));

    /// <summary>What the server's check says of one value.</summary>
    private async Task<PickedAnswer> CheckAsync(PickedQuestion question) =>
        (await new HrCorePickedValues(_db, new ReferenceDataProvider(_db), Regimes()).AskAsync([question]))[question];

    private static T Ok<T>(ActionResult<T> result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private async Task<OrgUnit> UnitAsync(string code, OrgUnit? parent = null)
    {
        var unit = new OrgUnit { Code = "U85-" + code, NameAr = "وحدة " + code, ParentId = parent?.Id };
        unit.MaterializedPath = $"{parent?.MaterializedPath ?? "/"}{unit.Id:D}/";
        _db.OrgUnits.Add(unit);
        await _db.SaveChangesAsync();
        return unit;
    }

    private async Task<Employee> EmployeeAsync(string name, EmploymentStatus status, OrgUnit? unit = null)
    {
        var employee = new Employee
        {
            NationalId = Guid.NewGuid().ToString("N")[..10],
            FirstName = name,
            LastName = "الاختبار",
            FullName = name + " الاختبار",
            BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            CurrentStatus = status,
            PrimaryOrgUnitId = unit?.Id
        };
        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();
        return employee;
    }

    private async Task CodeAsync(string code, DateTime? from, DateTime? to, bool active = true)
    {
        _db.ReferenceCatalogEntries.Add(new ReferenceCatalogEntry
        {
            TenantId = TenantDefaults.DefaultTenantId,
            CatalogKind = CatalogKind.Qualification,
            Code = code,
            NameAr = "مؤهل " + code,
            IsActive = active,
            ValidFrom = from,
            ValidTo = to
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Who_has_left_is_marked_in_the_list_and_absent_from_the_list_of_those_in_service()
    {
        var unit = await UnitAsync("A");
        var here = await EmployeeAsync("حاضر", EmploymentStatus.OnLeave, unit);
        var left = await EmployeeAsync("مغادر", EmploymentStatus.Retired, unit);
        var bare = await EmployeeAsync("بلاوحدة", EmploymentStatus.Resigned);

        var all = Ok(await Controller().SearchEmployees(null)).Items.ToDictionary(i => i.Id, i => i.Sublabel);
        Assert.Equal("وحدة A", all[here.Id]);
        Assert.Equal("وحدة A — انتهت خدمته", all[left.Id]);
        Assert.Equal("انتهت خدمته", all[bare.Id]);

        Assert.Equal(here.Id, Assert.Single(Ok(await Controller().SearchEmployees(null, inService: true)).Items).Id);

        Assert.Equal(PickedVerdict.Accepted, (await CheckAsync(Person(here.Id, inService: true))).Verdict);
        Assert.Equal(PickedVerdict.Left, (await CheckAsync(Person(left.Id, inService: true))).Verdict);
        // A field that may name one who has left (a settlement, a pension) accepts him.
        Assert.Equal(PickedVerdict.Accepted, (await CheckAsync(Person(left.Id, inService: false))).Verdict);
        Assert.Equal(PickedVerdict.Missing, (await CheckAsync(Person(Guid.NewGuid(), inService: false))).Verdict);

        static PickedQuestion Person(Guid id, bool inService) => new() { Lookup = HrLookupKind.Employee, Value = id.ToString("D"), InService = inService };
    }

    [Fact]
    public async Task A_fresh_question_about_ids_reads_the_database_and_says_who_is_in_service()
    {
        var person = await EmployeeAsync("موظف", EmploymentStatus.Active);
        Assert.True(Assert.Single(Ok(await Controller().GetEmployeesByIds(new LookupApiController.LookupByIdsRequest([person.Id]))).Items).InService);

        person.CurrentStatus = EmploymentStatus.Terminated;
        await _db.SaveChangesAsync();

        // A table's names may come from the cache; the check of a picked value never does.
        Assert.True(Assert.Single(Ok(await Controller().GetEmployeesByIds(new LookupApiController.LookupByIdsRequest([person.Id]))).Items).InService);
        Assert.False(Assert.Single(Ok(await Controller().GetEmployeesByIds(new LookupApiController.LookupByIdsRequest([person.Id]) { Fresh = true })).Items).InService);
    }

    [Fact]
    public async Task The_unit_of_an_employee_is_the_one_option_and_every_unit_names_what_stands_above_it()
    {
        var root = await UnitAsync("R");
        var branch = await UnitAsync("B", root);
        var office = await UnitAsync("B1", branch);
        var person = await EmployeeAsync("موظف", EmploymentStatus.Active, office);

        var own = Assert.Single(Ok(await Controller().SearchOrgUnits(null, ofEmployee: person.Id)).Items);
        Assert.Equal((office.Id, "وحدة R / وحدة B"), (own.Id, own.Above));

        Assert.Equal(PickedVerdict.Accepted, (await CheckAsync(UnitOf(office.Id, person.Id))).Verdict);
        Assert.Equal(PickedVerdict.NotOfEmployee, (await CheckAsync(UnitOf(branch.Id, person.Id))).Verdict);
        Assert.Equal(PickedVerdict.Missing, (await CheckAsync(UnitOf(Guid.NewGuid(), person.Id))).Verdict);

        // A branch's user reads no name from above his branch.
        var seen = Ok(await Controller(User(HrManagementRoles.BranchManager, branch.Id)).SearchOrgUnits(null)).Items.ToDictionary(i => i.Id, i => i.Above);
        Assert.Equal([branch.Id, office.Id], seen.Keys.OrderBy(k => k == office.Id));
        Assert.Null(seen[branch.Id]);
        Assert.Equal("وحدة B", seen[office.Id]);

        static PickedQuestion UnitOf(Guid unit, Guid employee) => new() { Lookup = HrLookupKind.OrgUnit, Value = unit.ToString("D"), OfEmployee = employee };
    }

    [Fact]
    public async Task A_unit_under_a_branch_is_accepted_as_the_list_offers_it()
    {
        var root = await UnitAsync("R");
        var (a, b) = (await UnitAsync("A", root), await UnitAsync("B", root));
        var office = await UnitAsync("A1", a);

        foreach (var unit in new[] { root, a, b, office })
        {
            var offered = Ok(await Controller().SearchOrgUnits(null, under: a.Id)).Items.Any(i => i.Id == unit.Id);
            var answer = await CheckAsync(new PickedQuestion { Lookup = HrLookupKind.OrgUnit, Value = unit.Id.ToString("D"), Under = a.Id });
            Assert.Equal(offered, answer.Verdict == PickedVerdict.Accepted);
        }
    }

    [Fact]
    public async Task A_code_is_offered_and_accepted_on_its_first_and_last_day_and_on_no_day_outside_them()
    {
        var (first, last) = (new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 30));
        await CodeAsync("Q1", first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), last.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        await CodeAsync("Q0", null, null, active: false);

        foreach (var (day, inForce) in new[] { (first.AddDays(-1), false), (first, true), (last, true), (last.AddDays(1), false) })
        {
            var offered = Ok(await Controller().SearchReferenceData("Qualification", null, asOf: day)).Items.Select(i => i.Code);
            Assert.Equal(inForce ? ["Q1"] : Array.Empty<string>(), offered);
            Assert.Equal(inForce ? PickedVerdict.Accepted : PickedVerdict.Ended, (await CheckAsync(Code("Q1", day))).Verdict);
            Assert.Equal(PickedVerdict.Ended, (await CheckAsync(Code("Q0", day))).Verdict);

            var asked = Ok(await Controller().GetReferenceDataByCode("Qualification", "Q1", asOf: day, includeEnded: true));
            Assert.Equal(inForce, asked.InForce);
        }

        Assert.Equal(PickedVerdict.Missing, (await CheckAsync(Code("NOPE", first))).Verdict);
        Assert.IsType<NotFoundResult>((await Controller().GetReferenceDataByCode("Qualification", "NOPE", asOf: first, includeEnded: true)).Result);

        static PickedQuestion Code(string code, DateOnly day) => new() { Reference = CatalogKind.Qualification, Value = code, AsOf = day };
    }

    [Fact]
    public async Task A_caller_that_asks_for_no_day_gets_the_answer_it_always_got()
    {
        await CodeAsync("Q1", null, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await CodeAsync("Q0", null, null, active: false);

        var one = Ok(await Controller().GetReferenceDataByCode("Qualification", "Q1"));
        Assert.Null(one.InForce);
        Assert.IsType<NotFoundResult>((await Controller().GetReferenceDataByCode("Qualification", "Q0")).Result);
    }

    [Fact]
    public async Task The_positions_of_a_unit_are_its_codes_once_each_with_the_frozen_marked()
    {
        var (a, b) = (await UnitAsync("A"), await UnitAsync("B"));
        var job = new JobCatalogEntry { JobCode = "J85", TitleAr = "محاسب", GradeCode = "G1", IsActive = true };
        _db.JobCatalogEntries.Add(job);
        void Position(string code, OrgUnit unit, int year, FundedPositionStatus status, Guid? of = null) =>
            _db.FundedPositions.Add(new FundedPosition { PositionCode = code, OrgUnitId = unit.Id, GradeCode = "G1", BudgetYear = year, Status = status, JobCatalogEntryId = of });
        Position("P-1", a, 2025, FundedPositionStatus.Vacant, job.Id);
        Position("P-1", a, 2026, FundedPositionStatus.Occupied, job.Id);
        Position("P-2", a, 2026, FundedPositionStatus.Frozen);
        Position("P-3", b, 2026, FundedPositionStatus.Vacant);
        await _db.SaveChangesAsync();

        var ofA = Ok(await Controller().SearchFundedPositions(null, a.Id)).Items;
        Assert.Equal([("P-1", "P-1 — محاسب", "وحدة A"), ("P-2", "P-2", "وحدة A — مجمد")], ofA.Select(p => (p.Code, p.Label, p.Sublabel!)));

        // A branch's user is offered his branch's only.
        var seen = Ok(await Controller(User(HrManagementRoles.BranchManager, b.Id)).SearchFundedPositions(null)).Items;
        Assert.Equal(["P-3"], seen.Select(p => p.Code));
    }

    [Fact]
    public async Task The_regimes_an_employee_may_change_to_are_those_of_the_rules_each_with_its_condition()
    {
        await LegislationRegisterSeeder.SeedAsync(_db);
        await ServiceRegimeSeeder.SeedAsync(_db, new LegislationRegisterProvider(_db));
        var classified = await EmployeeAsync("مصنف", EmploymentStatus.Active);
        var unclassified = await EmployeeAsync("بلانظام", EmploymentStatus.Active);
        _db.EmploymentRecords.Add(new EmploymentRecord { EmployeeId = classified.Id, PositionTitle = "محاسب", StartDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), LegalRegimeId = "law50" });
        await _db.SaveChangesAsync();

        var page = Ok(await Controller().GetRegimeTransitions(classified.Id, Regimes()));

        Assert.False(string.IsNullOrWhiteSpace(page.PresentRegime));
        Assert.NotEmpty(page.Items);
        Assert.All(page.Items, i => Assert.NotEqual("law50", i.Id));
        foreach (var offered in page.Items)
            Assert.Equal(new PickedAnswer(PickedVerdict.Accepted, offered.ConditionCode), await CheckAsync(Change(classified.Id, offered.Id)));
        Assert.Equal(PickedVerdict.Missing, (await CheckAsync(Change(classified.Id, "law50"))).Verdict);

        // Without a regime there is nothing to change from.
        Assert.Empty(Ok(await Controller().GetRegimeTransitions(unclassified.Id, Regimes())).Items);

        static PickedQuestion Change(Guid employee, string regime) => new() { Lookup = HrLookupKind.RegimeTransition, Value = regime, OfEmployee = employee };
    }
}
