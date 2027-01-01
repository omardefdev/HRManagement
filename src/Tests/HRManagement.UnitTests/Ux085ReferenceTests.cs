using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Seeding;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.MasterData;
using HR.Core.Web.Controllers;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Seeding;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-9, G-COD-14): the reference's page holds what the forms need — an agency corrects its own codes, its first own code takes no
/// national one away, a code in use is ended and not stopped, and a code in use that nobody defined is listed with its count.
/// </summary>
public sealed class Ux085ReferenceTests : IDisposable
{
    private static readonly Guid Agency = Guid.Parse("85000000-0000-4000-8000-0000000000b1");
    private static readonly Guid National = TenantDefaults.DefaultTenantId;
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public Ux085ReferenceTests()
    {
        _connection.Open();
        using var db = Db(National);
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private sealed class Tenant(Guid id) : ITenantContext
    {
        public Guid? TenantId => id;
        public bool IsPlatformOperator => false;
        public bool IsPlatformImpersonating => false;
        public Guid RequireTenantId() => id;
    }

    private HRCoreDbContext Db(Guid tenant) =>
        new(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options, new Tenant(tenant));

    private static ReferenceCatalogEntry Row(CatalogKind kind, string code, string name, string? source = SeedPackIds.NationalMdmSyria) => new()
    {
        TenantId = National,
        CatalogKind = kind,
        Code = code,
        NameAr = name,
        IsActive = true,
        SourceAuthority = source
    };

    private async Task NationalAsync(params ReferenceCatalogEntry[] rows)
    {
        await using var db = Db(National);
        db.ReferenceCatalogEntries.AddRange(rows);
        await db.SaveChangesAsync();
    }

    private static Employee Person(string nationalId) => new()
    {
        TenantId = National,
        NationalId = nationalId,
        FirstName = "موظف",
        LastName = "اختبار",
        FullName = "موظف اختبار",
        BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    [Fact]
    public async Task The_default_agency_corrects_ends_stops_and_brings_back_its_own_code_and_never_a_row_of_the_pack()
    {
        var pack = Row(CatalogKind.Qualification, "BACH", "إجازة جامعية");
        await NationalAsync(pack);
        await using var db = Db(National);
        var service = new ReferenceCatalogAdminService(db);

        var (own, error) = await service.CreateAsync(CatalogKind.Qualification, "SEC", "ثانوية", null, null, null);
        Assert.Null(error);
        Assert.False(service.IsPlatformOwned(own!));
        Assert.True(service.CanMutate(own!));
        var lastDay = new DateTime(2027, 6, 30, 0, 0, 0, DateTimeKind.Utc);
        Assert.Null((await service.UpdateAsync(own!.Id, "الشهادة الثانوية", null, null, lastDay)).Error);
        Assert.Equal(lastDay, (await db.ReferenceCatalogEntries.AsNoTracking().SingleAsync(e => e.Code == "SEC")).ValidTo);
        Assert.True((await service.DeactivateAsync(own.Id, null)).Success);
        Assert.True((await service.ReactivateAsync(own.Id)).Success);
        var saved = await db.ReferenceCatalogEntries.AsNoTracking().SingleAsync(e => e.Code == "SEC");
        // A code that is brought back has no last day any more.
        Assert.Equal(("الشهادة الثانوية", (DateTime?)null, true), (saved.NameAr, saved.ValidTo, saved.IsActive));

        Assert.True(service.IsPlatformOwned(pack));
        Assert.False(service.CanMutate(pack));
        Assert.NotNull((await service.UpdateAsync(pack.Id, "اسم آخر", null, null, null)).Error);
        Assert.False((await service.DeactivateAsync(pack.Id, null)).Success);
        Assert.Equal("إجازة جامعية", (await db.ReferenceCatalogEntries.AsNoTracking().SingleAsync(e => e.Code == "BACH")).NameAr);

        // The demo's patch wrote its rows with another source: they are the agency's own as well.
        var demo = Row(CatalogKind.Grade, "G1", "الدرجة الأولى", DemoMdmReferencePatch.SourceAuthority);
        Assert.True(service.CanMutate(demo));

        // For another agency every row of the default one is national.
        await using var other = Db(Agency);
        var others = new ReferenceCatalogAdminService(other);
        Assert.True(others.IsPlatformOwned(saved));
        Assert.False(others.CanMutate(saved));
    }

    [Fact]
    public async Task An_agencys_first_own_code_brings_the_national_ones_of_its_kind_with_their_dates_and_no_other_kind()
    {
        var ended = Row(CatalogKind.Qualification, "OLD", "شهادة قديمة");
        (ended.ValidFrom, ended.ValidTo, ended.ReplacedByCode) =
            (new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2010, 12, 31, 0, 0, 0, DateTimeKind.Utc), "BACH");
        await NationalAsync(Row(CatalogKind.Qualification, "BACH", "إجازة جامعية"), ended, Row(CatalogKind.Grade, "GR-01", "الدرجة الأولى"));

        await using (var db = Db(Agency))
        {
            Assert.Null((await new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "DIPL", "دبلوم تقاني", null, null, null)).Error);
        }

        await using var check = Db(Agency);
        var own = await check.ReferenceCatalogEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.TenantId == Agency).ToListAsync();
        Assert.Equal(["BACH", "DIPL", "OLD"], own.Select(e => e.Code).Order(StringComparer.Ordinal));
        Assert.All(own, e => Assert.Equal(CatalogKind.Qualification, e.CatalogKind));
        var old = own.Single(e => e.Code == "OLD");
        Assert.Equal((ended.ValidFrom, ended.ValidTo, ended.ReplacedByCode), (old.ValidFrom, old.ValidTo, old.ReplacedByCode));

        // What the forms offer after it: «BACH» is still there beside the new code, and the ended one did not come back.
        var offered = await new ReferenceDataProvider(check).SearchInForceAsync(CatalogKind.Qualification, null, DateOnly.FromDateTime(DateTime.UtcNow), 0, 50);
        Assert.Equal(["BACH", "DIPL"], offered.Select(e => e.Code).Order(StringComparer.Ordinal));

        // The second code copies nothing again, and the agency may correct its copy.
        var service = new ReferenceCatalogAdminService(check);
        Assert.Null((await service.CreateAsync(CatalogKind.Qualification, "TECH", "معهد متوسط", null, null, null)).Error);
        Assert.Equal(4, await check.ReferenceCatalogEntries.IgnoreQueryFilters().CountAsync(e => e.TenantId == Agency));
        Assert.True(service.CanMutate(own.Single(e => e.Code == "BACH")));
    }

    [Fact]
    public async Task An_agencys_own_name_for_a_national_code_wins_over_the_copy()
    {
        await NationalAsync(Row(CatalogKind.Qualification, "BACH", "إجازة جامعية"), Row(CatalogKind.Qualification, "MSCN", "ماجستير"));
        await using var db = Db(Agency);

        var (entry, error) = await new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "BACH", "إجازة الجهة", null, null, null);

        Assert.Null(error);
        Assert.Equal((Agency, "إجازة الجهة", (string?)null), (entry!.TenantId, entry.NameAr, entry.SourceAuthority));
        var own = await db.ReferenceCatalogEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.TenantId == Agency).ToListAsync();
        Assert.Equal(["BACH", "MSCN"], own.Select(e => e.Code).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_qualification_in_use_is_not_stopped_and_the_refusal_counts_in_arabic_and_says_how_to_end_it()
    {
        await using var db = Db(National);
        var service = new ReferenceCatalogAdminService(db);
        var (code, _) = await service.CreateAsync(CatalogKind.Qualification, "SEC", "ثانوية", null, null, null);
        var person = Person("85000000001");
        db.Employees.Add(person);
        db.Qualifications.Add(new Qualification { TenantId = National, EmployeeId = person.Id, QualificationCode = "SEC", Title = "الثانوية العامة" });
        await db.SaveChangesAsync();

        var (stopped, error) = await service.DeactivateAsync(code!.Id, null);

        Assert.False(stopped);
        Assert.Contains("مؤهل: 1", error, StringComparison.Ordinal);
        Assert.Contains("«صالح حتى»", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Qualification", error, StringComparison.Ordinal);
        Assert.Null((await service.UpdateAsync(code.Id, "ثانوية", null, null, new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc))).Error);
    }

    [Fact]
    public async Task Codes_in_use_that_nobody_defined_are_listed_with_their_counts_and_a_courses_id_is_none_of_them()
    {
        var ended = Row(CatalogKind.Qualification, "OLD", "شهادة قديمة");
        ended.ValidTo = new DateTime(2010, 12, 31, 0, 0, 0, DateTimeKind.Utc);
        await NationalAsync(Row(CatalogKind.Qualification, "BACH", "إجازة جامعية"), ended);
        await using var db = Db(National);
        var (first, second) = (Person("85000000001"), Person("85000000002"));
        db.Employees.AddRange(first, second);
        db.Qualifications.AddRange(
            new Qualification { TenantId = National, EmployeeId = first.Id, QualificationCode = "SEC", Title = "أ" },
            new Qualification { TenantId = National, EmployeeId = first.Id, QualificationCode = "SEC", Title = "ب" },
            new Qualification { TenantId = National, EmployeeId = second.Id, QualificationCode = "SEC", Title = "ج" },
            new Qualification { TenantId = National, EmployeeId = second.Id, QualificationCode = "BACH", Title = "د" },
            new Qualification { TenantId = National, EmployeeId = second.Id, QualificationCode = "OLD", Title = "هـ" },
            new Qualification { TenantId = National, EmployeeId = second.Id, QualificationCode = Guid.NewGuid().ToString("D"), Title = "دورة" });
        await db.SaveChangesAsync();
        var report = new UnreferencedQualificationCodeReport(db, new ReferenceDataProvider(db));

        Assert.Equal([new UnreferencedQualificationCode("SEC", 2, 0)], await report.ListAsync());

        // One act on the reference's page makes it right.
        Assert.Null((await new ReferenceCatalogAdminService(db).CreateAsync(CatalogKind.Qualification, "SEC", "ثانوية", null, null, null)).Error);
        Assert.Empty(await new UnreferencedQualificationCodeReport(db, new ReferenceDataProvider(db)).ListAsync());
    }

    [Fact]
    public async Task The_demos_patch_adds_the_three_qualifications_once_and_leaves_a_row_that_is_there()
    {
        var owners = Row(CatalogKind.Qualification, "UNI", "إجازة المالك", source: null);
        owners.IsActive = false;
        await NationalAsync(owners);
        await using var db = Db(National);

        var added = await DemoMdmReferencePatch.ApplyAsync(db);

        Assert.Equal(["MSC", "SEC"], added.Except(DemoMdmReferencePatch.Grades.Select(g => g.Code)).Order(StringComparer.Ordinal));
        Assert.Equal(DemoMdmReferencePatch.Grades.Count + 2, added.Count);
        var left = await db.ReferenceCatalogEntries.AsNoTracking().SingleAsync(e => e.Code == "UNI");
        Assert.Equal(("إجازة المالك", false), (left.NameAr, left.IsActive));
        Assert.Empty(await DemoMdmReferencePatch.ApplyAsync(db));
    }

    [Fact]
    public async Task The_references_api_changes_no_national_row_and_stops_no_code_in_use()
    {
        await NationalAsync(Row(CatalogKind.Qualification, "BACH", "إجازة"), Row(CatalogKind.Qualification, "SEC", "ثانوية", source: null), Row(CatalogKind.Qualification, "FREE", "غير مستعمل", source: null));
        await using var db = Db(National);
        var person = Person("85000000002");
        db.Employees.Add(person);
        db.Qualifications.Add(new Qualification { TenantId = National, EmployeeId = person.Id, QualificationCode = "SEC", Title = "الثانوية العامة" });
        await db.SaveChangesAsync();
        var ids = await db.ReferenceCatalogEntries.ToDictionaryAsync(e => e.Code, e => e.Id);
        var api = new ReferenceDataController(db, new ReferenceCatalogAdminService(db));
        static ReferenceDataController.CatalogEntryUpdateDto Dto(string name, bool active, string? source = null) => new(name, null, null, null, null, null, source, null, active);

        Assert.IsType<ConflictObjectResult>((await api.Update(ids["BACH"], Dto("غيره", true), default)).Result);
        Assert.IsType<ConflictObjectResult>(await api.Delete(ids["BACH"], default));
        Assert.IsType<ConflictObjectResult>((await api.Update(ids["SEC"], Dto("ثانوية", false), default)).Result);
        Assert.IsType<ConflictObjectResult>(await api.Delete(ids["SEC"], default));
        Assert.IsType<OkObjectResult>((await api.Update(ids["SEC"], Dto("الثانوية", true), default)).Result);
        Assert.IsType<NoContentResult>(await api.Delete(ids["FREE"], default));
        Assert.IsType<NotFoundResult>(await api.Delete(Guid.NewGuid(), default));

        db.ChangeTracker.Clear();
        Assert.Equal([("BACH", "إجازة", true), ("FREE", "غير مستعمل", false), ("SEC", "الثانوية", true)],
            (await db.ReferenceCatalogEntries.OrderBy(e => e.Code).ToListAsync()).Select(e => (e.Code, e.NameAr, e.IsActive)));
    }
}
