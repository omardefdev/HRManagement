using HR.Core.Domain.Entities;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.MasterData;
using HR.Core.Web.Controllers;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-84 (P-4, P-6, P-12): HR.Core's lookups on the real controller over a SQLite context — the job's answer says the grade's name or what
/// is wrong with it.
/// </summary>
public sealed partial class Ux084LookupTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private HRCoreDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        await EstablishmentMdmTestHelper.SeedReferenceCatalogAsync(_db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private LookupApiController Controller(System.Security.Claims.ClaimsPrincipal? user = null)
    {
        var referenceData = new ReferenceDataProvider(_db);
        var controller = new LookupApiController(
            _db,
            new OrgScopeService(_db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions()))),
            new MemoryCache(new MemoryCacheOptions()),
            new ConfigurationBuilder().Build(),
            Mock.Of<ITenantContext>(),
            referenceData,
            new EstablishmentReferenceValidator(referenceData));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user ?? new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity("test")) }
        };
        return controller;
    }

    private async Task<Guid> JobAsync(string gradeCode)
    {
        var job = new JobCatalogEntry { JobCode = "UX84-" + gradeCode, TitleAr = "وظيفة اختبار", GradeCode = gradeCode, IsActive = true };
        _db.JobCatalogEntries.Add(job);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return job.Id;
    }

    [Fact]
    public async Task The_jobs_answer_carries_the_grades_name_and_no_issue_when_the_reference_holds_it()
    {
        var id = await JobAsync("GR-05");

        var result = await Controller().GetJobCatalogEntry(id, CancellationToken.None);

        var dto = Assert.IsType<LookupApiController.JobCatalogLookupDetailDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("GR-05", dto.GradeCode);
        Assert.Equal("الدرجة الخامسة", dto.GradeNameAr);
        Assert.Null(dto.GradeIssue);
    }

    [Fact]
    public async Task The_jobs_answer_carries_the_checks_own_sentence_when_the_reference_refuses_the_grade()
    {
        var id = await JobAsync("G9");

        var result = await Controller().GetJobCatalogEntry(id, CancellationToken.None);

        var dto = Assert.IsType<LookupApiController.JobCatalogLookupDetailDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("G9", dto.GradeCode);
        Assert.Null(dto.GradeNameAr);
        Assert.Equal(EstablishmentReferenceValidator.GradeNotInReference("G9"), dto.GradeIssue);
        // The same sentence the server answers at the save.
        Assert.Equal(dto.GradeIssue, await new EstablishmentReferenceValidator(new ReferenceDataProvider(_db)).ValidateGradeCodeAsync("G9"));
    }

    [Fact]
    public async Task The_report_of_codes_in_use_lists_what_the_check_refuses_with_its_counts()
    {
        await JobAsync("G9");
        await JobAsync("GR-05");

        var report = await new UnreferencedGradeCodeReport(_db, new EstablishmentReferenceValidator(new ReferenceDataProvider(_db))).ListAsync();

        var row = Assert.Single(report);
        Assert.Equal(new UnreferencedGradeCode("G9", 1, 0), row);
    }
}
