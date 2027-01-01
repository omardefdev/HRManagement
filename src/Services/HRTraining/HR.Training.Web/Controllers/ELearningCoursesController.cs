using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Authorization;
using HR.Training.Domain.Entities;
using HR.Training.Infrastructure.Data;
using HR.Training.Web.Models;
using HR.Training.Domain.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;
using System.ComponentModel.DataAnnotations;

namespace HR.Training.Web.Controllers;

public class ELearningCoursesController(TrainingDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.ELearningCourses.AsNoTracking()
            .Include(c => c.Enrollments)
            .OrderBy(c => c.Code)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    public IActionResult Create() => View(new ELearningCourseInput());

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ELearningCourseInput input)
    {
        if (!ModelState.IsValid) return View(input);
        // PLAN-80 (P-4): a new course is not published; publishing is the approver's TogglePublish.
        var course = new ELearningCourse { IsPublished = false };
        input.ApplyTo(course);
        db.ELearningCourses.Add(course);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء الدورة الإلكترونية";
        return RedirectToAction(nameof(Details), new { id = course.Id });
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var course = await db.ELearningCourses.FindAsync(id);
        if (course == null) return NotFound();
        if (course.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        ViewData["Id"] = id;
        return View(ELearningCourseInput.From(course));
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ELearningCourseInput input)
    {
        var course = await db.ELearningCourses.FindAsync(id);
        if (course == null) return NotFound();
        if (course.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        if (!ModelState.IsValid) { ViewData["Id"] = id; return View(input); }
        input.ApplyTo(course);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الدورة";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var course = await db.ELearningCourses
            .Include(c => c.Modules).ThenInclude(m => m.Lessons)
            .Include(c => c.Enrollments)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);
        if (course == null) return NotFound();
        return View(course);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddModule(
        Guid courseId, [Display(Name = "الترتيب"), Range(1, int.MaxValue)] int order, [Display(Name = "عنوان الوحدة")] string title)
    {
        var course = await db.ELearningCourses.FindAsync(courseId);
        if (course == null) return NotFound();
        if (course.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id = courseId }); }
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Error"] = "عنوان الوحدة مطلوب";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        db.CourseModules.Add(new CourseModule { ELearningCourseId = courseId, Order = order, Title = title });
        await db.SaveChangesAsync();
        TempData["Success"] = "تمت إضافة الوحدة";
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddLesson(
        Guid courseId, Guid moduleId, [Display(Name = "الترتيب"), Range(1, int.MaxValue)] int order, [Display(Name = "عنوان الدرس")] string title, string? content, Guid? contentFileId, string? externalResourceUrl)
    {
        var module = await db.CourseModules.FindAsync(moduleId);
        if (module == null) return NotFound();
        if (await db.ELearningCourses.AsNoTracking().AnyAsync(c => c.Id == module.ELearningCourseId && c.ArchivedAt != null))
        { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id = courseId }); }
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Error"] = "عنوان الدرس مطلوب";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        db.Lessons.Add(new Lesson { CourseModuleId = moduleId, Order = order, Title = title, Content = content, ContentFileId = contentFileId, ExternalResourceUrl = externalResourceUrl });
        await db.SaveChangesAsync();
        TempData["Success"] = "تمت إضافة الدرس";
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePublish(Guid id)
    {
        var course = await db.ELearningCourses.FindAsync(id);
        if (course == null) return NotFound();
        if (course.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        course.IsPublished = !course.IsPublished;
        await db.SaveChangesAsync();
        TempData["Success"] = course.IsPublished ? "تم نشر الدورة" : "تم إلغاء نشر الدورة";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-10): archived instead of deleted; its learners, their progress and their certificates stay as they are.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var item = await db.ELearningCourses.FindAsync(id);
        if (item == null) return NotFound();
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var refusal = TrainingArchive.TryArchive(item, actor.Value, DateTime.UtcNow);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُرشفت الدورة الإلكترونية";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id)
    {
        var item = await db.ELearningCourses.FindAsync(id);
        if (item == null) return NotFound();
        var refusal = TrainingArchive.TryRestore(item);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُعيد من الأرشيف";
        return RedirectToAction(nameof(Details), new { id });
    }
}
