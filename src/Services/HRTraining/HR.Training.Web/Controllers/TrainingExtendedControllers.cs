using Microsoft.AspNetCore.Authorization;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Services;
using HR.Training.Web.Models;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Web.Controllers;

public class TrainingPlansController(TrainingDbContext db) : Controller
{
    /// <summary>PLAN-80 (P-10), PLAN-85 (P-7): a plan's courses name courses of the agency, and no archived one it did not name before.</summary>
    private async Task RefuseCoursesAsync(TrainingPlanInput input, string? stored)
    {
        if (await CourseChoices.RefusalAsync(db, input.PlannedCourseIds, stored) is { } refusal)
            ModelState.AddModelError(nameof(TrainingPlanInput.PlannedCourseIds), $"الدورات المخطط لها: {refusal}");
    }

    private async Task<IActionResult> FormAsync(TrainingPlanInput input, Guid? id = null, string? stored = null)
    {
        ViewBag.OldCourses = TrainingCourseList.Unread(stored);
        ViewData["Id"] = id;
        ViewBag.Courses = await CourseChoices.OptionsAsync(db, input.PlannedCourseIds);
        return View(input);
    }

    public async Task<IActionResult> Index() =>
        View(await db.TrainingPlans.AsNoTracking().OrderByDescending(x => x.Year).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public Task<IActionResult> Create() => FormAsync(new TrainingPlanInput { Year = DateTime.UtcNow.Year });

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TrainingPlanInput input)
    {
        await RefuseCoursesAsync(input, null);
        if (!ModelState.IsValid) return await FormAsync(input);
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var plan = new TrainingPlan { CreatedBy = actor, EditedBy = actor };
        input.ApplyTo(plan);
        db.TrainingPlans.Add(plan);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء خطة التدريب";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var p = await db.TrainingPlans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        ViewBag.CourseNames = await CourseChoices.NamesAsync(db, p.PlannedCourses);
        ViewBag.Nominations = await db.TrainingNominations.AsNoTracking().Include(n => n.Course)
            .Where(n => n.TrainingPlanId == id).OrderByDescending(n => n.NominatedAt).ToListAsync();
        return View(p);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var p = await db.TrainingPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (p.ApprovedAt != null) { TempData["Error"] = "لا يمكن تعديل خطة معتمدة"; return RedirectToAction(nameof(Details), new { id }); }
        return await FormAsync(TrainingPlanInput.From(p), id, p.PlannedCourses);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, TrainingPlanInput input)
    {
        var p = await db.TrainingPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (p.ApprovedAt != null) { TempData["Error"] = "لا يمكن تعديل خطة معتمدة"; return RedirectToAction(nameof(Details), new { id }); }
        await RefuseCoursesAsync(input, p.PlannedCourses);
        if (!ModelState.IsValid) return await FormAsync(input, id, p.PlannedCourses);
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        input.ApplyTo(p);
        // PLAN-80 (P-4): the last who prepared the plan's content; the approver must be neither him nor its creator.
        p.EditedBy = actor;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث خطة التدريب";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id)
    {
        var p = await db.TrainingPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (p.ApprovedAt != null) { TempData["Error"] = "الخطة معتمدة مسبقاً"; return RedirectToAction(nameof(Details), new { id }); }
        var actor = TrainingActor.Id(User);
        if (!TrainingSeparationOfDuties.MayApprovePlan(actor, p.CreatedBy, TrainingSeparationOfDuties.LastEditor(p.EditedBy, p.UpdatedBy)))
        {
            TempData["Error"] = actor is null ? TrainingSeparationOfDuties.UnknownActor : TrainingSeparationOfDuties.PlanSameActor;
            return RedirectToAction(nameof(Details), new { id });
        }
        p.ApprovedBy = actor;
        p.ApprovedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد خطة التدريب";
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class QualificationCodesController(TrainingDbContext db) : Controller
{
    /// <summary>PLAN-80 (P-10), PLAN-85 (P-7): a code's required courses name courses of the agency, and no archived one it did not name before.</summary>
    private async Task RefuseCoursesAsync(QualificationCodeInput input, string? stored)
    {
        if (await CourseChoices.RefusalAsync(db, input.RequiredCourseIds, stored) is { } refusal)
            ModelState.AddModelError(nameof(QualificationCodeInput.RequiredCourseIds), $"الدورات المطلوبة: {refusal}");
    }

    private async Task<IActionResult> FormAsync(QualificationCodeInput input, Guid? id = null, string? stored = null)
    {
        ViewBag.OldCourses = TrainingCourseList.Unread(stored);
        ViewData["Id"] = id;
        ViewBag.Courses = await CourseChoices.OptionsAsync(db, input.RequiredCourseIds);
        return View(input);
    }

    public async Task<IActionResult> Index() =>
        View(await db.QualificationCodes.AsNoTracking().OrderBy(x => x.Code).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public Task<IActionResult> Create() => FormAsync(new QualificationCodeInput());

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(QualificationCodeInput input)
    {
        await RefuseCoursesAsync(input, null);
        if (!ModelState.IsValid) return await FormAsync(input);
        var code = new QualificationCode();
        input.ApplyTo(code);
        db.QualificationCodes.Add(code);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة رمز التأهيل";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var q = await db.QualificationCodes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (q == null) return NotFound();
        ViewBag.CourseNames = await CourseChoices.NamesAsync(db, q.RequiredCourses);
        return View(q);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var q = await db.QualificationCodes.FindAsync(id);
        if (q == null) return NotFound();
        if (q.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        return await FormAsync(QualificationCodeInput.From(q), id, q.RequiredCourses);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, QualificationCodeInput input)
    {
        var q = await db.QualificationCodes.FindAsync(id);
        if (q == null) return NotFound();
        if (q.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        await RefuseCoursesAsync(input, q.RequiredCourses);
        if (!ModelState.IsValid) return await FormAsync(input, id, q.RequiredCourses);
        input.ApplyTo(q);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث رمز التأهيل";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-10): archived instead of deleted; its gap analyses and the courses it names stay as they are.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var item = await db.QualificationCodes.FindAsync(id);
        if (item == null) return NotFound();
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var refusal = TrainingArchive.TryArchive(item, actor.Value, DateTime.UtcNow);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُرشف رمز التأهيل";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id)
    {
        var item = await db.QualificationCodes.FindAsync(id);
        if (item == null) return NotFound();
        var refusal = TrainingArchive.TryRestore(item);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُعيد من الأرشيف";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> GapAnalysis(Guid qualificationCodeId, Guid employeeId)
    {
        if (await this.ForbidIfEmployeeOutOfScopeAsync(
                User, employeeId, db.EmployeeOrgUnitSnapshots, db.OrgUnitSnapshots) is { } denied)
            return denied;

        var qc = await db.QualificationCodes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == qualificationCodeId);
        if (qc == null) return NotFound();

        var completedCourseIds = await db.TrainingEnrollments
            .Where(e => e.EmployeeId == employeeId && e.Status == EnrollmentStatus.Completed)
            .Select(e => e.CourseId)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();

        var analysis = TrainingGapAnalysis.AnalyzeGap(completedCourseIds, qc.RequiredCourses);

        var allCourses = await db.TrainingCourses.AsNoTracking()
            .Where(c => analysis.RequiredCourseIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.TitleAr);

        ViewBag.QualificationCode = qc;
        ViewBag.EmployeeId = employeeId;
        ViewBag.CourseNames = allCourses;
        return View(analysis);
    }
}

public class TrainingProvidersController(TrainingDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.TrainingProviders.AsNoTracking().OrderBy(x => x.Name).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new TrainingProviderInput());

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TrainingProviderInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var provider = new TrainingProvider();
        input.ApplyTo(provider);
        db.TrainingProviders.Add(provider);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة مزود التدريب";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var p = await db.TrainingProviders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        return View(p);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var p = await db.TrainingProviders.FindAsync(id);
        if (p == null) return NotFound();
        if (p.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        ViewData["Id"] = id;
        return View(TrainingProviderInput.From(p));
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, TrainingProviderInput input)
    {
        var p = await db.TrainingProviders.FindAsync(id);
        if (p == null) return NotFound();
        if (p.ArchivedAt is not null) { TempData["Error"] = TrainingArchive.NotEditable; return RedirectToAction(nameof(Details), new { id }); }
        if (!ModelState.IsValid) { ViewData["Id"] = id; return View(input); }
        input.ApplyTo(p);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث مزود التدريب";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-10): archived instead of deleted; its courses stay as they are.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var item = await db.TrainingProviders.FindAsync(id);
        if (item == null) return NotFound();
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var refusal = TrainingArchive.TryArchive(item, actor.Value, DateTime.UtcNow);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُرشف مقدم التدريب";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id)
    {
        var item = await db.TrainingProviders.FindAsync(id);
        if (item == null) return NotFound();
        var refusal = TrainingArchive.TryRestore(item);
        if (refusal is null) await db.SaveChangesAsync();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "أُعيد من الأرشيف";
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class TrainingNominationsController(TrainingDbContext db, TrainingEnrollmentService enrollments) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.TrainingNominations.AsNoTracking().Include(n => n.Course).OrderByDescending(x => x.NominatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    private async Task PopulateNominationListsAsync()
    {
        // PLAN-80 (P-10): an archived course takes no nomination.
        ViewBag.Courses = await CourseChoices.OneAsync(db, HttpContext.RequestAborted);
        ViewBag.TrainingPlans = await HrOptionList.ReadAsync(
            db.TrainingPlans.AsNoTracking().OrderByDescending(p => p.Year), p => p.Id, p => p.Year.ToString(), ct: HttpContext.RequestAborted);
    }

    public async Task<IActionResult> Create()
    {
        await PopulateNominationListsAsync();
        return View(new TrainingNominationInput());
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TrainingNominationInput input)
    {
        if (input.CourseId is Guid courseId && await db.TrainingCourses.AsNoTracking().AnyAsync(c => c.Id == courseId && c.ArchivedAt != null))
            ModelState.AddModelError(nameof(TrainingNominationInput.CourseId), TrainingArchive.CourseArchived);
        if (!ModelState.IsValid)
        {
            await PopulateNominationListsAsync();
            return View(input);
        }
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        db.TrainingNominations.Add(new TrainingNomination
        {
            EmployeeId = input.EmployeeId!.Value,
            CourseId = input.CourseId!.Value,
            TrainingPlanId = input.TrainingPlanId,
            // PLAN-80 (P-4): who nominated is the session's user, never a value of the form.
            NominatedBy = actor,
            NominatedAt = DateTime.UtcNow,
            Status = ApprovalStatus.Pending
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الترشيح";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var n = await db.TrainingNominations.Include(x => x.Course).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (n == null) return NotFound();
        // PLAN-80 (P-5): the enrollment this nomination made, else the employee's open one in the course.
        var enrollment = await db.TrainingEnrollments.AsNoTracking().FirstOrDefaultAsync(e => e.NominationId == n.Id)
            ?? await db.TrainingEnrollments.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeId == n.EmployeeId && e.CourseId == n.CourseId
                && (e.Status == EnrollmentStatus.Enrolled || e.Status == EnrollmentStatus.Attended));
        ViewBag.Enrollment = enrollment;
        return View(n);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id)
    {
        var n = await db.TrainingNominations.FindAsync(id);
        if (n == null) return NotFound();
        if (n.Status != ApprovalStatus.Pending)
        {
            TempData["Error"] = "الترشيح ليس قيد الانتظار";
            return RedirectToAction(nameof(Details), new { id });
        }
        var actor = TrainingActor.Id(User);
        if (!TrainingSeparationOfDuties.MayDecideNomination(actor, n.NominatedBy))
        {
            TempData["Error"] = actor is null ? TrainingSeparationOfDuties.UnknownActor : TrainingSeparationOfDuties.NominationSameActor;
            return RedirectToAction(nameof(Details), new { id });
        }

        n.Status = ApprovalStatus.Approved;
        n.DecidedBy = actor;
        n.DecidedAt = DateTime.UtcNow;

        // PLAN-85 (P-7): the nomination carries its plan's id and the plan's page lists it from there; the plan's own list of courses is not
        // written here (this approval used to replace it with its own line).
        // PLAN-80 (P-5): the enrollment, its checklist and its first step are saved with the nomination's approval; a refusal (an open
        // enrollment of the employee in the course) writes nothing and the nomination stays pending.
        var outcome = await enrollments.EnrollFromNominationAsync(n, actor!.Value);
        if (!outcome.Enrolled)
        {
            TempData["Error"] = outcome.Refusal;
            return RedirectToAction(nameof(Details), new { id });
        }
        TempData["Success"] = "تم اعتماد الترشيح وتسجيل الموظف في الدورة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(Guid id)
    {
        var n = await db.TrainingNominations.FindAsync(id);
        if (n == null) return NotFound();
        if (n.Status != ApprovalStatus.Pending) { TempData["Error"] = "الترشيح ليس قيد الانتظار"; return RedirectToAction(nameof(Details), new { id }); }
        var actor = TrainingActor.Id(User);
        if (!TrainingSeparationOfDuties.MayDecideNomination(actor, n.NominatedBy))
        {
            TempData["Error"] = actor is null ? TrainingSeparationOfDuties.UnknownActor : TrainingSeparationOfDuties.NominationSameActor;
            return RedirectToAction(nameof(Details), new { id });
        }
        n.Status = ApprovalStatus.Rejected;
        n.DecidedBy = actor;
        n.DecidedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم رفض الترشيح";
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class MissionFilesController(TrainingDbContext db, IPublishEndpoint publish) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.MissionFiles.AsNoTracking().OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new MissionFileInput { StartDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(MissionFileInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        var mission = new MissionFile { Status = MissionStatus.Proposed, CreatedBy = actor, EditedBy = actor };
        input.ApplyTo(mission);
        db.MissionFiles.Add(mission);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء ملف البعثة";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var m = await db.MissionFiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return NotFound();
        return View(m);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayEdit(m.Status)) { TempData["Error"] = MissionRules.NotProposed; return RedirectToAction(nameof(Details), new { id }); }
        ViewData["Id"] = id;
        return View(MissionFileInput.From(m));
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, MissionFileInput input)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayEdit(m.Status)) { TempData["Error"] = MissionRules.NotProposed; return RedirectToAction(nameof(Details), new { id }); }
        if (!ModelState.IsValid) { ViewData["Id"] = id; return View(input); }
        var editor = TrainingActor.Id(User);
        if (editor is null) return Forbid();
        input.ApplyTo(m);
        // PLAN-80 (review): the last who prepared the mission; its decider must be neither him, its creator nor its reviewer.
        m.EditedBy = editor;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث ملف البعثة";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-6): the first step — the organiser reviews a proposed mission; its creator may review his own.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(Guid id)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayReview(m.Status)) { TempData["Error"] = MissionRules.NotProposed; return RedirectToAction(nameof(Details), new { id }); }
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();
        m.Status = MissionStatus.Reviewed;
        m.ReviewedBy = actor;
        m.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "تمت مراجعة الإيفاد وأُحيل إلى المعتمد";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-80 (P-6): the second step — the approver, neither the mission's creator nor its reviewer, approves a reviewed mission by its
    /// administrative decision. <see cref="IMissionApproved"/> is published once, in this save, under the mission's deterministic id.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id, MissionDecisionInput input)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayDecide(m.Status)) { TempData["Error"] = MissionRules.NotReviewed; return RedirectToAction(nameof(Details), new { id }); }
        var refusal = MissionRules.DecisionRefusal(input.DecisionNumber, input.DecisionDate, DamascusToday());
        if (refusal is not null) { TempData["Error"] = refusal; return RedirectToAction(nameof(Details), new { id }); }
        var actor = TrainingActor.Id(User);
        if (!TrainingSeparationOfDuties.MayDecideMission(actor, m.CreatedBy, m.EditedBy, m.ReviewedBy))
        {
            TempData["Error"] = actor is null ? TrainingSeparationOfDuties.UnknownActor : TrainingSeparationOfDuties.MissionSameActor;
            return RedirectToAction(nameof(Details), new { id });
        }

        m.Status = MissionStatus.Approved;
        m.DecidedBy = actor;
        m.DecidedAt = DateTime.UtcNow;
        m.DecisionNumber = input.DecisionNumber!.Trim();
        m.DecisionDate = input.DecisionDate;

        await publish.Publish<IMissionApproved>(new
        {
            MissionFileId = m.Id,
            m.EmployeeId,
            m.Destination,
            StartDate = m.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            EndDate = m.EndDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) ?? new DateTime(DateTime.MaxValue.Ticks, DateTimeKind.Utc),
            CorrelationId = m.Id,
            SourceSystem = "HR.Training",
            TenantId = (Guid?)m.TenantId,
            DecisionNumber = m.DecisionNumber,
            DecisionDate = m.DecisionDate,
        }, ctx => ctx.MessageId = DeterministicMessageId.For<IMissionApproved>(m.Id));
        await db.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد الإيفاد بقرار إداري";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-80 (P-6): the approver rejects a reviewed mission with a reason; a rejection is final.</summary>
    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(Guid id, string? reason)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayDecide(m.Status)) { TempData["Error"] = MissionRules.NotReviewed; return RedirectToAction(nameof(Details), new { id }); }
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = MissionRules.RejectionReasonRequired; return RedirectToAction(nameof(Details), new { id }); }
        var actor = TrainingActor.Id(User);
        if (!TrainingSeparationOfDuties.MayDecideMission(actor, m.CreatedBy, m.EditedBy, m.ReviewedBy))
        {
            TempData["Error"] = actor is null ? TrainingSeparationOfDuties.UnknownActor : TrainingSeparationOfDuties.MissionSameActor;
            return RedirectToAction(nameof(Details), new { id });
        }

        var trimmed = reason.Trim();
        m.Status = MissionStatus.Rejected;
        m.DecidedBy = actor;
        m.DecidedAt = DateTime.UtcNow;
        m.RejectionReason = trimmed.Length > MissionRules.RejectionReasonMaxLength ? trimmed[..MissionRules.RejectionReasonMaxLength] : trimmed;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم رفض الإيفاد";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkOngoing(Guid id)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayMarkOngoing(m.Status)) { TempData["Error"] = "البعثة ليست معتمدة"; return RedirectToAction(nameof(Details), new { id }); }
        m.Status = MissionStatus.Ongoing;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحويل البعثة إلى جارية";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(Guid id)
    {
        var m = await db.MissionFiles.FindAsync(id);
        if (m == null) return NotFound();
        if (!MissionRules.MayComplete(m.Status)) { TempData["Error"] = "البعثة ليست جارية"; return RedirectToAction(nameof(Details), new { id }); }
        m.Status = MissionStatus.Completed;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إكمال البعثة";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static DateOnly DamascusToday() =>
        DateOnly.FromDateTime(HRManagement.ServiceDefaults.Localization.HrLocalTime.ToLocal(DateTime.UtcNow, HRManagement.ServiceDefaults.Localization.HrLocalTime.Zone));
}

public class TrainingResultsController(TrainingDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.TrainingResults.AsNoTracking()
            .Include(r => r.Enrollment).ThenInclude(e => e.Course)
            .OrderByDescending(x => x.GradedAt ?? DateTime.MinValue)
            .Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var r = await db.TrainingResults
            .Include(x => x.Enrollment).ThenInclude(e => e.Course)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        return View(r);
    }
}
