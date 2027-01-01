using System.Security.Claims;
using System.Text.Json;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Services;
using HR.Training.Web.Controllers;
using HR.Training.Web.Models;
using HRManagement.SharedKernel.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-7): the courses of a plan and of a qualification code are chosen from the catalogue and stored as the JSON list of ids the
/// column always held; an approved nomination no longer replaces its plan's list; the reader takes both shapes.
/// </summary>
public sealed class Ux085CourseListTests
{
    private static readonly Guid Actor = Guid.Parse("85000000-0000-4000-8000-0000000000d1");
    private readonly TrainingDbContext _db =
        new(new DbContextOptionsBuilder<TrainingDbContext>().UseInMemoryDatabase($"ux085-{Guid.NewGuid():N}").Options);

    private T Controller<T>(T controller) where T : Controller
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Actor.ToString("D"))], "test"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private async Task<Guid> CourseAsync(string code, bool archived = false)
    {
        var course = new TrainingCourse { Code = code, TitleAr = $"دورة {code}", ArchivedAt = archived ? DateTime.UtcNow : null };
        _db.TrainingCourses.Add(course);
        await _db.SaveChangesAsync();
        return course.Id;
    }

    [Fact]
    public void The_reader_takes_the_ids_and_the_course_of_an_approval_and_no_other_id()
    {
        var (a, b, nomination, employee) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var approval = JsonSerializer.Serialize(new object[] { new { nominationId = nomination, courseId = b, employeeId = employee, approvedAt = DateTime.UtcNow } });

        Assert.Equal([b], TrainingCourseList.Read(approval));
        Assert.Equal([a, b], TrainingCourseList.Read($"[\"{a}\",{approval[1..^1]},\"{a}\",\"AC80-X\",7,null]"));
        Assert.Empty(TrainingCourseList.Read($"{{\"courseId\":\"{a}\"}}"));
        Assert.Empty(TrainingCourseList.Read("[1,"));
    }

    [Fact]
    public void What_is_written_is_what_the_gap_analysis_reads()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(TrainingCourseList.Write([]));
        Assert.Null(TrainingCourseList.Write([Guid.Empty]));
        Assert.Equal(JsonSerializer.Serialize(new[] { a, b }), TrainingCourseList.Write([a, b, a]));
        Assert.Equal([b], TrainingGapAnalysis.AnalyzeGap([a], TrainingCourseList.Write([a, b])).MissingCourseIds);
    }

    [Fact]
    public async Task A_plan_takes_courses_of_the_agency_and_refuses_an_unknown_and_an_archived_one()
    {
        var (course, archived) = (await CourseAsync("K1"), await CourseAsync("K2", archived: true));

        Assert.IsType<RedirectToActionResult>(await Controller(new TrainingPlansController(_db))
            .Create(new TrainingPlanInput { Year = 2027, PlannedCourseIds = [course] }));
        var plan = await _db.TrainingPlans.SingleAsync();
        Assert.Equal(JsonSerializer.Serialize(new[] { course }), plan.PlannedCourses);

        foreach (var (chosen, sentence) in new[] { (Guid.NewGuid(), TrainingArchive.UnknownCourseNamed), (archived, TrainingArchive.ArchivedCourseNamed) })
        {
            var controller = Controller(new TrainingPlansController(_db));
            var view = Assert.IsType<ViewResult>(await controller.Edit(plan.Id, new TrainingPlanInput { Year = 2027, PlannedCourseIds = [course, chosen] }));
            Assert.Equal($"الدورات المخطط لها: {sentence}", Assert.Single(controller.ModelState[nameof(TrainingPlanInput.PlannedCourseIds)]!.Errors).ErrorMessage);
            Assert.NotNull(view.ViewData["Courses"]);
            Assert.Equal([course], TrainingCourseList.Read(plan.PlannedCourses));
        }
    }

    [Fact]
    public async Task A_code_keeps_a_course_archived_or_gone_since_it_was_chosen_and_its_page_names_them()
    {
        var (course, archived, gone) = (await CourseAsync("K3"), await CourseAsync("K4", archived: true), Guid.NewGuid());
        var code = new QualificationCode { Code = "Q", TitleAr = "تأهيل", RequiredCourses = TrainingCourseList.Write([archived, gone]) };
        _db.QualificationCodes.Add(code);
        await _db.SaveChangesAsync();

        var options = await CourseChoices.OptionsAsync(_db, [archived, gone]);
        Assert.Equal(3, options.Count);
        Assert.Equal(["قيمة قديمة"], options.Where(o => o.Value == gone.ToString("D")).Select(o => o.Text));
        Assert.Contains(options, o => o.Selected && o.Text.EndsWith(TrainingArchive.ArchivedMark, StringComparison.Ordinal));

        var edit = new QualificationCodeInput { Code = "Q", TitleAr = "تأهيل", RequiredCourseIds = [archived, gone, course] };
        Assert.IsType<RedirectToActionResult>(await Controller(new QualificationCodesController(_db)).Edit(code.Id, edit));
        Assert.Equal([archived, gone, course], TrainingCourseList.Read(code.RequiredCourses));
        Assert.Equal([$"دورة K4 (K4) — {TrainingArchive.ArchivedMark}", "قيمة قديمة", "دورة K3 (K3)"],
            await CourseChoices.NamesAsync(_db, code.RequiredCourses));
    }

    [Fact]
    public async Task An_approved_nomination_leaves_its_plans_courses_as_they_are_and_the_plans_page_lists_it()
    {
        var (course, nominated) = (await CourseAsync("K5"), await CourseAsync("K6"));
        var plan = new TrainingPlan { Year = 2027, PlannedCourses = TrainingCourseList.Write([course]) };
        var nomination = new TrainingNomination
        {
            EmployeeId = Guid.NewGuid(),
            CourseId = nominated,
            TrainingPlanId = plan.Id,
            NominatedBy = Guid.NewGuid(),
            Status = ApprovalStatus.Pending
        };
        _db.AddRange(plan, nomination);
        await _db.SaveChangesAsync();

        await Controller(new TrainingNominationsController(_db, new TrainingEnrollmentService(_db))).Approve(nomination.Id);

        Assert.Equal(ApprovalStatus.Approved, nomination.Status);
        Assert.Equal([course], TrainingCourseList.Read(plan.PlannedCourses));
        var page = Assert.IsType<ViewResult>(await Controller(new TrainingPlansController(_db)).Details(plan.Id));
        Assert.Equal(nomination.Id, Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<TrainingNomination>>(page.ViewData["Nominations"])).Id);
        Assert.Equal(["دورة K5 (K5)"], Assert.IsAssignableFrom<IReadOnlyList<string>>(page.ViewData["CourseNames"]));
        Assert.Equal(1, await _db.TrainingEnrollments.CountAsync(e => e.Status == EnrollmentStatus.Enrolled));
    }

    [Fact]
    public async Task Names_typed_before_the_list_existed_are_shown_as_old_values_and_stay_until_the_courses_are_chosen()
    {
        var course = await CourseAsync("K7");
        var plan = new TrainingPlan { Year = 2027, PlannedCourses = """["السلامة المهنية"]""" };
        var code = new QualificationCode { Code = "Q7", TitleAr = "تأهيل", RequiredCourses = $"""["{course}","إسعاف أولي",{"{"}"nominationId":"{Guid.NewGuid()}"{"}"}]""" };
        _db.AddRange(plan, code);
        await _db.SaveChangesAsync();
        var (names, mixed) = (plan.PlannedCourses, code.RequiredCourses);

        // The page prints what somebody wrote; a row without a name may hold the ids of people, so only its place is said.
        Assert.Equal(["السلامة المهنية — قيمة قديمة"], await CourseChoices.NamesAsync(_db, names));
        Assert.Equal(["دورة K7 (K7)", "إسعاف أولي — قيمة قديمة", "بلا اسم — قيمة قديمة"], await CourseChoices.NamesAsync(_db, mixed));
        var form = Assert.IsType<ViewResult>(await Controller(new TrainingPlansController(_db)).Edit(plan.Id));
        Assert.Equal(["السلامة المهنية"], Assert.IsAssignableFrom<IReadOnlyList<string>>(form.ViewData["OldCourses"]));

        // Another field is changed and the courses are left alone.
        Assert.IsType<RedirectToActionResult>(await Controller(new TrainingPlansController(_db)).Edit(plan.Id, new TrainingPlanInput { Year = 2028 }));
        Assert.Equal((2028, names), (plan.Year, plan.PlannedCourses));
        await Controller(new QualificationCodesController(_db)).Edit(code.Id, new QualificationCodeInput { Code = "Q7", TitleAr = "تأهيل آخر", RequiredCourseIds = [course] });
        Assert.Equal(("تأهيل آخر", mixed), (code.TitleAr, code.RequiredCourses));

        // The right ones take their place, and a list without an old name may be emptied as before.
        await Controller(new TrainingPlansController(_db)).Edit(plan.Id, new TrainingPlanInput { Year = 2028, PlannedCourseIds = [course] });
        Assert.Equal(TrainingCourseList.Write([course]), plan.PlannedCourses);
        await Controller(new TrainingPlansController(_db)).Edit(plan.Id, new TrainingPlanInput { Year = 2028 });
        Assert.Null(plan.PlannedCourses);
    }
}
