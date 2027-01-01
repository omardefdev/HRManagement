using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.ServiceDefaults.Input;
using HRManagement.Web.Shared.TagHelpers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-11): a drop-down is whole, or says it is not: up to 500 rows in the order of the query, the value the record holds kept, a search
/// box from fifteen options on. And two rules of P-10 that stand behind their lists: a pay change's grade, the goal of a workforce plan.
/// </summary>
public sealed class Ux085OptionListTests
{
    private static HRCoreDbContext Db() =>
        new(new DbContextOptionsBuilder<HRCoreDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<List<JobCatalogEntry>> JobsAsync(HRCoreDbContext db, int count)
    {
        var jobs = Enumerable.Range(1, count).Select(n => new JobCatalogEntry { JobCode = $"J{n:0000}", TitleAr = $"وظيفة {n}", GradeCode = "G5" }).ToList();
        db.JobCatalogEntries.AddRange(jobs);
        await db.SaveChangesAsync();
        return jobs;
    }

    private static (string Attributes, string After) Render(IEnumerable<SelectListItem> items)
    {
        var output = new TagHelperOutput("select", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        new HrOptionListTagHelper { Items = items }.Process(new TagHelperContext([], new Dictionary<object, object>(), "x"), output);
        return (string.Join(" ", output.Attributes.Select(a => $"{a.Name}={a.Value}")), output.PostElement.GetContent(System.Text.Encodings.Web.HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All)));
    }

    [Theory]
    [InlineData(51)]
    [InlineData(500)]
    public async Task A_list_that_fits_is_whole_in_its_order_and_says_nothing(int count)
    {
        await using var db = Db();
        await JobsAsync(db, count);

        var list = await HrOptionList.ReadAsync(db.JobCatalogEntries.OrderByDescending(j => j.JobCode), j => j.Id, j => j.JobCode + " — " + j.TitleAr);

        Assert.Equal(count, list.Count);
        Assert.Null(list.Note);
        Assert.Equal($"J{count:0000} — وظيفة {count}", list.First().Text);
        Assert.Equal("J0001 — وظيفة 1", list.Last().Text);
        Assert.Equal(("data-hr-picker=select", ""), Render(list));
    }

    [Fact]
    public async Task A_list_that_does_not_fit_says_so_and_keeps_the_value_the_record_holds()
    {
        await using var db = Db();
        var jobs = await JobsAsync(db, 502);
        var last = jobs[^1];

        var list = await HrOptionList.ReadAsync(db.JobCatalogEntries.OrderBy(j => j.JobCode), j => j.Id, j => j.JobCode, last.Id);

        Assert.Equal(501, list.Count);
        Assert.Equal((last.Id.ToString(), "J0502", true), (list.Last().Value, list.Last().Text, list.Last().Selected));
        Assert.Equal("القائمة تعرض أول 500", list.Note);
        Assert.Contains("القائمة تعرض أول 500", Render(list).After, StringComparison.Ordinal);
        // A value that is nobody's is not added: the list names what there is.
        Assert.Equal(500, (await HrOptionList.ReadAsync(db.JobCatalogEntries.OrderBy(j => j.JobCode), j => j.Id, j => j.JobCode, Guid.NewGuid())).Count);
    }

    [Fact]
    public async Task The_newest_of_a_list_that_only_grows_say_how_many_they_are_and_a_short_list_has_no_search_box()
    {
        await using var db = Db();
        await JobsAsync(db, 51);
        var newest = db.JobCatalogEntries.OrderByDescending(j => j.JobCode);

        var cut = await HrOptionList.ReadNewestAsync(newest, j => j.Id, j => j.JobCode, 50, "آخر 50 تشغيلاً");
        Assert.Equal((50, "آخر 50 تشغيلاً", "J0051"), (cut.Count, cut.Note, cut.First().Text));
        Assert.Null((await HrOptionList.ReadNewestAsync(newest, j => j.Id, j => j.JobCode, 51, "آخر 51")).Note);

        var texts = await HrOptionList.ReadTextAsync(db.JobCatalogEntries.Select(j => j.GradeCode).Distinct().OrderBy(g => g), "G5");
        Assert.Equal(("G5", true), (Assert.Single(texts).Text, texts.Single().Selected));
        Assert.Equal(("", ""), Render(texts));
        // Any other list of options is left as it is, however long.
        Assert.Equal(("", ""), Render(Enumerable.Range(1, 40).Select(n => new SelectListItem($"{n}", $"{n}"))));
    }

    [Fact]
    public async Task Names_that_come_from_elsewhere_are_asked_for_the_rows_that_stay()
    {
        await using var db = Db();
        await JobsAsync(db, 501);
        var asked = 0;

        var list = await HrOptionList.ReadNamedAsync(db.JobCatalogEntries.OrderBy(j => j.JobCode), j => j.Id, rows =>
        {
            asked = rows.Count;
            return Task.FromResult<Func<JobCatalogEntry, string>>(j => $"اسم {j.JobCode}");
        });

        Assert.Equal((500, 500), (asked, list.Count));
        Assert.Equal("اسم J0001", list.First().Text);
        Assert.NotNull(list.Note);
    }

    /// <summary>The form offers the grades of the scales in force on the day the change starts; the command accepts those and no other.</summary>
    [Fact]
    public async Task A_pay_change_takes_a_grade_of_a_scale_in_force_on_its_first_day()
    {
        var harness = await new Iam053SalaryChangeHarness().SeedAsync();
        await using var db = harness.Db();
        PayGrade Of(string scale, DateTime from, DateTime? to, bool active, string code) => new()
        {
            SalaryScale = new SalaryScale { Code = scale, NameAr = scale, EffectiveFrom = from, EffectiveTo = to, IsActive = active },
            GradeCode = code,
            GradeNameAr = code,
            BaseSalary = 5000m,
            MinSalary = 4000m,
            MaxSalary = 9000m
        };
        static DateTime Day(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        var ended = Of("S-2024", Day(2024, 1, 1), Day(2025, 12, 31), true, "O1");
        var stopped = Of("S-OFF", Day(2026, 1, 1), null, false, "X1");
        var next = Of("S-2027", Day(2026, 12, 1), null, true, "N1");
        db.AddRange(ended, stopped, next);
        await db.SaveChangesAsync();

        foreach (var (grade, from) in new[] { (ended, new DateOnly(2026, 11, 1)), (stopped, new DateOnly(2026, 11, 1)), (next, new DateOnly(2026, 11, 1)) })
        {
            var refused = await harness.SubmitAsync(salary: null, grade: grade.Id, effectiveFrom: from);
            Assert.False(refused.Success);
            Assert.Equal(PayProfileChangeMessages.GradeNotInForce, refused.Error);
        }
        Assert.Equal(0, await harness.RequestCountAsync());

        // The next scale's grade from the day it starts; and a request for the salary alone is not asked about a grade.
        var accepted = await harness.SubmitAsync(salary: null, grade: next.Id, effectiveFrom: new DateOnly(2026, 12, 1));
        Assert.True(accepted.Success, accepted.Error);
        var other = await new Iam053SalaryChangeHarness().SeedAsync();
        Assert.True((await other.SubmitAsync(salary: 5000m)).Success);
    }

    [Fact]
    public async Task A_plans_goal_takes_a_job_or_a_grade_and_the_jobs_grade_is_its_own()
    {
        await using var db = Db();
        var job = (await JobsAsync(db, 1))[0];
        var stopped = new JobCatalogEntry { JobCode = "OLD", TitleAr = "موقوفة", GradeCode = "G1", IsActive = false };
        var plan = new WorkforcePlan { Title = "خطة", FiscalYear = 2027, OrgUnitId = Guid.NewGuid() };
        db.AddRange(stopped, plan);
        await db.SaveChangesAsync();
        var service = new WorkforcePlanService(db);
        async Task<string> RefusalAsync(Guid? jobId, string? grade) =>
            (await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddLineAsync(plan.Id, grade, jobId, 3, 3m))).Message;

        await service.AddLineAsync(plan.Id, null, job.Id, 3, 3m);
        await service.AddLineAsync(plan.Id, "g5", job.Id, 2, 2m);
        await service.AddLineAsync(plan.Id, " G7 ", null, 1, 1m);
        Assert.Equal(["G5", "G5", "G7"], (await db.WorkforcePlanLines.AsNoTracking().ToListAsync()).Select(l => l.GradeCode).Order());

        Assert.StartsWith("الدرجة: للوظيفة المختارة درجتها", await RefusalAsync(job.Id, "G7"), StringComparison.Ordinal);
        Assert.StartsWith("دليل الوظيفة: ", await RefusalAsync(stopped.Id, null), StringComparison.Ordinal);
        Assert.StartsWith("دليل الوظيفة: ", await RefusalAsync(Guid.NewGuid(), null), StringComparison.Ordinal);
        Assert.StartsWith("اختر الوظيفة أو الدرجة", await RefusalAsync(null, " "), StringComparison.Ordinal);
        Assert.Equal(3, await db.WorkforcePlanLines.CountAsync());
    }
}
