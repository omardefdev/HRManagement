using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Services;
using HR.Training.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Training.Web.Controllers;

public class TrainingEnrollmentsController : Controller
{
    private readonly TrainingDbContext _db;
    private readonly IFileReferenceClient _fileRefs;
    private readonly TrainingEnrollmentService _enrollments;
    private readonly TrainingCertificateService _certificates;

    public TrainingEnrollmentsController(
        TrainingDbContext db, IFileReferenceClient fileRefs, TrainingEnrollmentService enrollments, TrainingCertificateService certificates)
    {
        _db = db;
        _fileRefs = fileRefs;
        _enrollments = enrollments;
        _certificates = certificates;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _db.TrainingEnrollments
            .Include(e => e.Course)
            .Include(e => e.Result)
            .AsNoTracking()
            .Where(e => e.Status != EnrollmentStatus.Cancelled)
            .OrderByDescending(e => e.EnrolledAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());
    }

    private async Task PopulateCoursesAsync() =>
        ViewBag.Courses = new SelectList(
            await _db.TrainingCourses.AsNoTracking().Where(c => c.ArchivedAt == null)
                .OrderBy(c => c.Code).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(), "Id", "TitleAr");

    /// <summary>PLAN-80 (P-5, D-80-1): the direct enrollment is the approver's act, with a written reason; the organiser nominates.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    public async Task<IActionResult> Create()
    {
        await PopulateCoursesAsync();
        return View(new DirectEnrollmentInput());
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DirectEnrollmentInput input)
    {
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        if (ModelState.IsValid)
        {
            var outcome = await _enrollments.EnrollDirectlyAsync(input.CourseId!.Value, input.EmployeeId!.Value, input.Reason, actor.Value);
            if (outcome.Enrolled)
            {
                TempData["Success"] = "تم تسجيل الموظف في الدورة";
                return RedirectToAction(nameof(Details), new { id = outcome.Enrollment!.Id });
            }
            ModelState.AddModelError(string.Empty, outcome.Refusal!);
        }

        await PopulateCoursesAsync();
        return View(input);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await _db.TrainingEnrollments
            .Include(x => x.Course).ThenInclude(c => c.Provider)
            .Include(x => x.Result)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound();
        ViewBag.Checklist = await _db.TrainingChecklists.AsNoTracking()
            .Where(c => c.EnrollmentId == id).OrderBy(c => c.Step).ToListAsync();
        // PLAN-80 (P-8): the enrollment's certificate is the register's; the old CertificateNo column is read by nobody.
        ViewBag.Certificate = await _certificates.OfAsync(CertificateKind.Classroom, id);
        ViewBag.PassMark = TrainingPassMark.For(e.Course?.PassMark);
        return View(e);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    public async Task<IActionResult> Complete(Guid id)
    {
        var e = await _db.TrainingEnrollments
            .Include(x => x.Result)
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound();
        if (!TrainingEnrollmentRules.IsOpen(e.Status))
        {
            TempData["Warning"] = NotOpen;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.PassMark = TrainingPassMark.For(e.Course?.PassMark);
        return View(e);
    }

    public const string NotOpen = "التسجيل مكتمل أو راسب أو ملغى";

    public class CompleteVm
    {
        public Guid EnrollmentId { get; set; }

        /// <summary>PLAN-80 (review): required and read invariantly («72.5» from a number field binds in ar-SY too); nothing is 0 by default.</summary>
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = TrainingPassMark.ScoreOutOfRange)]
        [ModelBinder(typeof(HRManagement.ServiceDefaults.Localization.HrInvariantDecimalModelBinder))]
        public decimal? Score { get; set; }
        public Guid? CertificateFileId { get; set; }
        public string? EvaluationNotes { get; set; }
    }

    /// <summary>
    /// PLAN-80 (P-8, D-TBH-10): the result by the course's pass mark. Below it the enrollment is Failed — the result and the completion step
    /// are recorded, and there is no certificate, no file and no message. At or above it the enrollment is Completed, and the certificate is
    /// issued by <see cref="TrainingCertificateService"/>, which publishes <c>ITrainingCompleted</c> once, in the same save. The first step's
    /// evidence is still the gate.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(CompleteVm vm)
    {
        var e = await _db.TrainingEnrollments
            .Include(x => x.Result)
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == vm.EnrollmentId);
        if (e == null) return NotFound();
        if (!TrainingEnrollmentRules.IsOpen(e.Status))
        {
            TempData["Warning"] = NotOpen;
            return RedirectToAction(nameof(Details), new { id = e.Id });
        }
        if (!ModelState.IsValid || vm.Score is not decimal score || !TrainingPassMark.IsValidScore(score))
        {
            TempData["Error"] = TrainingPassMark.ScoreOutOfRange;
            return RedirectToAction(nameof(Complete), new { id = e.Id });
        }

        var checklist = await _db.TrainingChecklists.Where(c => c.EnrollmentId == e.Id).ToListAsync();
        if (!TrainingChecklistDefaults.PreCompleteGate(checklist))
        {
            TempData["Error"] = "أكمل خطوة التسجيل بدليل قبل الإتمام";
            return RedirectToAction(nameof(Details), new { id = e.Id });
        }

        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var passed = TrainingPassMark.Passes(score, TrainingPassMark.For(e.Course?.PassMark));

        // Before any write: the holder's name, read once from HR.Core (a pass only).
        string? holder = null;
        if (passed)
        {
            holder = await _certificates.MaskedHolderAsync(e.EmployeeId);
            if (holder is null)
            {
                TempData["Error"] = TrainingCertificateService.HolderUnavailable;
                return RedirectToAction(nameof(Complete), new { id = e.Id });
            }

            if (vm.CertificateFileId.HasValue)
            {
                try
                {
                    await _fileRefs.RegisterReferenceAsync(
                        vm.CertificateFileId.Value,
                        FileReferenceClientExtensions.BuildHolderKey(
                            HrFileServices.HrTraining, nameof(TrainingEnrollment), e.Id, nameof(TrainingEnrollment.CertificateFileId)));
                }
                catch (Exception ex)
                {
                    TempData["Error"] = $"مرفق الشهادة مرفوض (FILE-002): {ex.Message}";
                    return RedirectToAction(nameof(Complete), new { id = e.Id });
                }
            }
        }

        var completedAt = DateTime.UtcNow;
        e.Status = passed ? EnrollmentStatus.Completed : EnrollmentStatus.Failed;
        e.FinalScore = score;
        e.CertificateFileId = passed ? vm.CertificateFileId : null;
        if (e.Result == null)
        {
            _db.TrainingResults.Add(new TrainingResult
            {
                EnrollmentId = e.Id,
                Score = score,
                EvaluationNotes = vm.EvaluationNotes,
                GradedBy = actor,
                GradedAt = completedAt
            });
        }

        var completedStep = checklist.FirstOrDefault(c => c.Step == TrainingChecklistStep.Completed);
        if (completedStep is not null && !completedStep.IsCompleted)
            TrainingChecklistDefaults.Mark(completedStep, actor, $"score:{score}");

        if (!passed)
        {
            await _db.SaveChangesAsync();
            TempData["Success"] = "سُجّلت النتيجة: راسب — لا تصدر شهادة";
            return RedirectToAction(nameof(Details), new { id = e.Id });
        }

        var certificate = await _certificates.IssueAsync(new CertificateRequest(
            CertificateKind.Classroom, e.Id, e.EmployeeId, e.CourseId, e.Course?.TitleAr ?? string.Empty, e.Course?.Code, score, completedAt,
            e.CertificateFileId, e.Course?.ProviderId, e.Course?.DurationDays), holder!, issued =>
        {
            var certStep = checklist.FirstOrDefault(c => c.Step == TrainingChecklistStep.CertificateIssued);
            if (certStep is not null && !certStep.IsCompleted)
                TrainingChecklistDefaults.Mark(certStep, actor, $"certificate:{issued.Id:D}");
        });

        TempData["Success"] = $"تم تسجيل إتمام التدريب — رمز الشهادة {CertificateCode.Format(certificate.Code)}";
        return RedirectToAction(nameof(Details), new { id = e.Id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var e = await _db.TrainingEnrollments.FindAsync(id);
        if (e == null) return NotFound();
        if (!TrainingEnrollmentRules.IsOpen(e.Status))
        {
            TempData["Error"] = "لا يمكن إلغاء تسجيل مكتمل أو راسب أو ملغى";
            return RedirectToAction(nameof(Details), new { id });
        }
        e.Status = EnrollmentStatus.Cancelled;
        e.CancelledAt = DateTime.UtcNow;
        e.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء التسجيل" : reason.Trim();
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم إلغاء التسجيل (soft-cancel)";
        return RedirectToAction(nameof(Index));
    }
}
