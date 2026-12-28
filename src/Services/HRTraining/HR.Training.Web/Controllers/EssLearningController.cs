using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace HR.Training.Web.Controllers;

[Authorize(Policy = HrManagementPolicies.ModuleEss)]
[Route("[controller]")]
// PLAN-51 (§4, P-6): replaces the module filter's name list; it names the class policy every action here already requires.
[ModulePolicyOverride(HrManagementPolicies.ModuleEss)]
// PLAN-84 (D-84-4): the gateway now exposes the page to every employee, a branch-scoped one included. Self-service: the employee's own
// enrolments by his employee id, and the published courses (reference data); no unit's records.
[OrgScopeNotApplicable("self-service: the employee's own e-learning, by his employee id; the courses are reference data")]
public class EssLearningController(TrainingDbContext db, TrainingCertificateService certificates) : Controller
{
    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index()
    {
        var employeeId = HrOrgScopeVisibility.GetEmployeeId(User);
        var courses = await db.ELearningCourses
            .Where(c => c.IsPublished && c.ArchivedAt == null)
            .OrderBy(c => c.TitleAr)
            .AsNoTracking()
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();

        ViewBag.EnrolledCourseIds = employeeId is null
            ? new List<Guid>()
            : await db.LearningEnrollments
                .Where(e => e.EmployeeId == employeeId.Value)
                .Select(e => e.ELearningCourseId)
                .ToListAsync();

        return View(courses);
    }

    [HttpPost("Enroll")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(Guid courseId)
    {
        var employeeId = HrOrgScopeVisibility.GetEmployeeId(User);
        if (employeeId is null) return Forbid();

        var course = await db.ELearningCourses.FindAsync(courseId);
        if (course is null || !course.IsPublished || course.ArchivedAt is not null)
        {
            TempData["Error"] = "الدورة غير متاحة";
            return RedirectToAction(nameof(Index));
        }

        var exists = await db.LearningEnrollments
            .AnyAsync(e => e.ELearningCourseId == courseId && e.EmployeeId == employeeId.Value);
        if (!exists)
        {
            db.LearningEnrollments.Add(new LearningEnrollment
            {
                ELearningCourseId = courseId,
                EmployeeId = employeeId.Value,
                Status = LearningEnrollmentStatus.Enrolled
            });
            await db.SaveChangesAsync();
            TempData["Success"] = "تم الالتحاق بالدورة";
        }
        return RedirectToAction(nameof(MyLearning));
    }

    [HttpGet("MyLearning")]
    public async Task<IActionResult> MyLearning()
    {
        var employeeId = HrOrgScopeVisibility.GetEmployeeId(User);
        if (employeeId is null) return Forbid();

        var enrollments = await db.LearningEnrollments
            .Include(e => e.ELearningCourse)
            .Where(e => e.EmployeeId == employeeId.Value)
            .OrderByDescending(e => e.EnrolledAt)
            .Take(SearchFilterBase.MaxPageSize)
            .AsNoTracking()
            .ToListAsync();
        // PLAN-80 (P-8): the employee's certificates are the register's.
        var ids = enrollments.Select(e => e.Id).ToList();
        ViewBag.CertifiedEnrollmentIds = await db.TrainingCertificates.AsNoTracking()
            .Where(c => c.Kind == CertificateKind.ELearning && ids.Contains(c.EnrollmentId) && c.EmployeeId == employeeId.Value)
            .Select(c => c.EnrollmentId)
            .ToListAsync();
        return View(enrollments);
    }

    [HttpPost("UpdateProgress")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProgress(Guid enrollmentId, int progressPercent)
    {
        var employeeId = HrOrgScopeVisibility.GetEmployeeId(User);
        if (employeeId is null) return Forbid();

        var enrollment = await db.LearningEnrollments
            .Include(e => e.ELearningCourse)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.EmployeeId == employeeId.Value);
        if (enrollment is null) return NotFound();

        enrollment.ProgressPercent = LearningCompletionRules.ClampProgress(progressPercent);
        enrollment.Status = LearningCompletionRules.StatusFor(enrollment.ProgressPercent);

        if (!LearningCompletionRules.IsComplete(enrollment.ProgressPercent))
        {
            enrollment.CompletedAt = null;
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تحديث نسبة الإنجاز";
            return RedirectToAction(nameof(MyLearning));
        }

        enrollment.CompletedAt ??= DateTime.UtcNow;
        // PLAN-80 (P-8): the first completion issues the certificate and its one message; a later post of 100 % issues and publishes nothing.
        if (await certificates.OfAsync(CertificateKind.ELearning, enrollment.Id) is not null)
        {
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تحديث نسبة الإنجاز";
            return RedirectToAction(nameof(MyLearning));
        }

        var holder = await certificates.MaskedHolderAsync(enrollment.EmployeeId);
        if (holder is null)
        {
            TempData["Error"] = TrainingCertificateService.HolderUnavailable;
            return RedirectToAction(nameof(MyLearning));
        }

        await certificates.IssueAsync(new CertificateRequest(
            CertificateKind.ELearning, enrollment.Id, enrollment.EmployeeId, enrollment.ELearningCourseId,
            enrollment.ELearningCourse?.TitleAr ?? string.Empty, enrollment.ELearningCourse?.Code, 100m, enrollment.CompletedAt.Value,
            SourceSystem: "HR.Training.EssLearning"), holder);
        TempData["Success"] = "أكملت الدورة وتم إصدار شهادتك";
        return RedirectToAction(nameof(MyLearning));
    }

    [HttpGet("Certificate/{enrollmentId}")]
    public async Task<IActionResult> Certificate(Guid enrollmentId)
    {
        var employeeId = HrOrgScopeVisibility.GetEmployeeId(User);
        if (employeeId is null) return Forbid();

        var enrollment = await db.LearningEnrollments
            .Include(e => e.ELearningCourse)
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.EmployeeId == employeeId.Value);
        if (enrollment is null) return NotFound();
        var certificate = await certificates.OfAsync(CertificateKind.ELearning, enrollment.Id);
        if (certificate is null || certificate.EmployeeId != employeeId.Value) return NotFound();
        ViewBag.Certificate = certificate;
        return View(enrollment);
    }
}
