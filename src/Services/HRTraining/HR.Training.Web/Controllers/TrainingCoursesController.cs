using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Authorization;
using HR.Training.Domain.Entities;
using HR.Training.Infrastructure.Data;
using HR.Training.Web.Models;
using HR.Training.Domain.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Training.Web.Controllers;

public class TrainingCoursesController(TrainingDbContext db) : Controller
{
    // PLAN-80 (P-10): an archived provider is offered to no course; the course that has one keeps it.
    private async Task PopulateProviders(Guid? current) =>
        ViewBag.Providers = await HrOptionList.ReadAsync(
            db.TrainingProviders.AsNoTracking().Where(p => p.ArchivedAt == null || p.Id == current).OrderBy(p => p.Name), p => p.Id, p => p.Name,
            current, HttpContext.RequestAborted);

    private async Task RefuseArchivedProviderAsync(Guid? providerId, Guid? current = null)
    {
        if (providerId is Guid id && id != current
            && await db.TrainingProviders.AsNoTracking().AnyAsync(p => p.Id == id && p.ArchivedAt != null))
            ModelState.AddModelError(nameof(TrainingCourseInput.ProviderId), TrainingArchive.ProviderArchived);
    }

    public async Task<IActionResult> Index() =>
        View(await db.TrainingCourses.AsNoTracking().Include(c => c.Provider).OrderBy(c => c.Code).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Create()
    {
        await PopulateProviders(null);
        return View(new TrainingCourseInput());
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TrainingCourseInput input)
    {
        await RefuseArchivedProviderAsync(input.ProviderId);
        if (!ModelState.IsValid)
        {
            await PopulateProviders(null);
            return View(input);
        }
        var course = new TrainingCourse();
        input.ApplyTo(course);
        db.TrainingCourses.Add(course);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة الدورة";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var c = await db.TrainingCourses
            .Include(x => x.Provider)
            .Include(x => x.Enrollments)
            .Include(x => x.Nominations)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        return View(c);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var c = await db.TrainingCourses.FindAsync(id);
        if (c == null) return NotFound();
        if (c.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        await PopulateProviders(c.ProviderId);
        ViewData["Id"] = id;
        return View(TrainingCourseInput.From(c));
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, TrainingCourseInput input)
    {
        var c = await db.TrainingCourses.FindAsync(id);
        if (c == null) return NotFound();
        if (c.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        await RefuseArchivedProviderAsync(input.ProviderId, c.ProviderId);
        if (!ModelState.IsValid)
        {
            await PopulateProviders(c.ProviderId);
            ViewData["Id"] = id;
            return View(input);
        }
        input.ApplyTo(c);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الدورة";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-10): archived instead of deleted; its enrollments, results and certificates stay as they are.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var item = await db.TrainingCourses.FindAsync(id);
        if (item == null) return NotFound();
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var refusal = TrainingArchive.TryArchive(item, actor.Value, DateTime.UtcNow);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُرشفت الدورة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id)
    {
        var item = await db.TrainingCourses.FindAsync(id);
        if (item == null) return NotFound();
        var refusal = TrainingArchive.TryRestore(item);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُعيد من الأرشيف";
        return RedirectToAction(nameof(Details), new { id });
    }
}
