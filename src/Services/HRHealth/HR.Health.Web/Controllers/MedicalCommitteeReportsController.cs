using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Infrastructure.Services;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// PLAN-78 (P-7, G-TBH-02): a committee's report — proposed by a sitting member of a committee that can sit, for a record with an active
/// consent; attended and voted by each member himself, once, while it is a draft; its session closed by its maker or the chair when the
/// quorum and the majority are reached; approved or rejected by the director, who neither made nor attended it. Only an approved report
/// has an effect, and it never changes afterwards but by a revision decision. The pages are open to the clinicians and the director; the
/// clinicians' writes check the clinical role itself, the director's acts are his role's alone.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthCommitteeAccess)]
[OrgScopeCentralOnly("PLAN-78: the medical committee's decisions are the agency's occupational-health office's, central")]
public class MedicalCommitteeReportsController(
    HealthDbContext db,
    MedicalCommitteeDecisionService decisions,
    TimeProvider clock) : Controller
{
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, HrLocalTime.Zone));

    public async Task<IActionResult> Index() =>
        View(await db.MedicalCommitteeReports.AsNoTracking()
            .OrderBy(x => x.Status == MedicalCommitteeReportStatus.Approved || x.Status == MedicalCommitteeReportStatus.Rejected)
            .ThenByDescending(x => x.CommitteeDate)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var report = await db.MedicalCommitteeReports.AsNoTracking()
            .Include(r => r.MedicalRecord)
            .Include(r => r.Attendance)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == id);
        if (report is null) return NotFound();

        var members = report.CommitteeId is Guid committeeId
            ? await db.MedicalCommitteeMembers.AsNoTracking().Where(m => m.CommitteeId == committeeId).ToListAsync()
            : [];
        var me = HealthActor.Id(User);
        var today = Today;
        var clinician = HealthActor.IsClinician(User);
        var director = HealthActor.IsDirector(User);
        ViewBag.CommitteeName = report.CommitteeId is Guid cid
            ? await db.MedicalCommittees.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Name).FirstOrDefaultAsync()
            : null;
        ViewBag.CanEdit = clinician && MedicalCommitteeDecisionRules.CheckEdit(report, me) is null;
        ViewBag.CanAttend = MedicalCommitteeDecisionRules.CheckAttendance(report, members, me, clinician, today) is null;
        ViewBag.CanClose = clinician && MedicalCommitteeDecisionRules.CheckCloser(report, members, me, today) is null;
        ViewBag.CanDecide = director && report.Status == MedicalCommitteeReportStatus.QuorumReached
            && report.MakerId != me && report.Attendance.All(a => a.UserId != me);
        ViewBag.CanRevise = clinician && report.Status == MedicalCommitteeReportStatus.Approved && report.RevisedByReportId is null
            && !await db.MedicalCommitteeReports.AsNoTracking().AnyAsync(r => r.RevisesReportId == id && r.Status != MedicalCommitteeReportStatus.Rejected);
        ViewBag.Quorum = report.Status == MedicalCommitteeReportStatus.Draft && report.CommitteeId is not null
            ? MedicalCommitteeDecisionRules.EvaluateQuorum(members, report.Attendance, today)
            : null;
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalCommitteeReportView", $"ReportId={id}");
        return View(report);
    }

    /// <summary>
    /// The proposal's form, opened from the medical record's page (its employee shown by name), or — for a revision (P-10) — from the
    /// approved report it revises.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Create(Guid? recordId, Guid? revises)
    {
        if (revises is Guid originalId)
            recordId = await db.MedicalCommitteeReports.AsNoTracking().Where(r => r.Id == originalId).Select(r => (Guid?)r.MedicalRecordId).FirstOrDefaultAsync();
        var record = recordId is Guid rid
            ? await db.MedicalRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid && !r.IsCancelled)
            : null;
        if (record is null)
        {
            TempData["Error"] = "افتح الملف الطبي للموظف ثم اقترح منه تقرير اللجنة";
            return RedirectToAction("Index", "MedicalRecords");
        }

        await LoadFormAsync(record);
        return View(new MedicalCommitteeReportInput { MedicalRecordId = record.Id, CommitteeDate = Today, RevisesReportId = revises });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Create(MedicalCommitteeReportInput input)
    {
        var record = input.MedicalRecordId is Guid rid
            ? await db.MedicalRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid)
            : null;
        if (record is null || record.IsCancelled)
        {
            TempData["Error"] = "الملف الطبي غير موجود أو ملغى";
            return RedirectToAction("Index", "MedicalRecords");
        }

        var me = HealthActor.Id(User);
        var today = Today;
        var committee = input.CommitteeId is Guid cid ? await db.MedicalCommittees.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cid) : null;
        var members = committee is null ? [] : await db.MedicalCommitteeMembers.AsNoTracking().Where(m => m.CommitteeId == committee.Id).ToListAsync();
        var consents = await db.MedicalConsents.AsNoTracking().Where(c => c.MedicalRecordId == record.Id).ToListAsync();

        // PLAN-78 (P-10): a revision names an approved report of the same record, with a reason, and needs no new consent.
        string? revisionError = null;
        if (input.RevisesReportId is Guid originalId)
        {
            var original = await db.MedicalCommitteeReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == originalId);
            var openRevision = await db.MedicalCommitteeReports.AsNoTracking()
                .AnyAsync(r => r.RevisesReportId == originalId && r.Status != MedicalCommitteeReportStatus.Rejected);
            revisionError = MedicalCommitteeDecisionRules.CheckRevision(original, record.Id, openRevision, input.RevisionReason);
        }

        var consentError = input.RevisesReportId is null && !HealthPrivacyRules.HasActiveConsent(record, consents, UtcNow)
            ? MedicalCommitteeDecisionRules.NoConsentMessage
            : null;
        var error = MedicalCommitteeDecisionRules.CheckProposer(committee, members, me, HealthActor.IsClinician(User), today)
            ?? revisionError
            ?? consentError
            ?? (string.IsNullOrWhiteSpace(input.Findings) ? MedicalCommitteeDecisionRules.MissingFindingsMessage : null)
            ?? MedicalCommitteeDecisionRules.CheckDecisionFields(
                input.Recommendation, input.EffectiveDate, input.DutyFirstDay, input.DutyReviewDay, input.CompensationAmount, input.CompensationLegalReference);
        if (error is null && !ModelState.IsValid)
            error = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault();
        if (error is not null)
        {
            TempData["Error"] = error;
            await LoadFormAsync(record);
            return View(input);
        }

        var report = new MedicalCommitteeReport
        {
            MedicalRecordId = record.Id,
            CommitteeId = committee!.Id,
            MakerId = me,
            IssuedBy = HealthActor.Name(User),
            Status = MedicalCommitteeReportStatus.Draft,
            RevisesReportId = input.RevisesReportId,
            RevisionReason = input.RevisesReportId is null
                ? null
                : HealthPrivacyRules.Truncate(input.RevisionReason!.Trim(), MedicalCommitteeReport.ReasonMaxLength)
        };
        Apply(report, input, today);
        db.MedicalCommitteeReports.Add(report);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            // Two revisions of one original at once: UX_MedicalCommitteeReports_OneOpenRevision lets one in.
            TempData["Error"] = MedicalCommitteeDecisionRules.OpenRevisionMessage;
            return RedirectToAction(nameof(Details), new { id = input.RevisesReportId });
        }

        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalCommitteeReportProposed", $"ReportId={report.Id}");
        TempData["Success"] = "اقتُرح تقرير اللجنة مسودةً: يسجّل كل عضو حضوره وصوته ثم تُغلق الجلسة";
        return RedirectToAction(nameof(Details), new { id = report.Id });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var report = await db.MedicalCommitteeReports.AsNoTracking().Include(r => r.MedicalRecord).Include(r => r.Attendance)
            .AsSplitQuery().FirstOrDefaultAsync(r => r.Id == id);
        if (report?.MedicalRecord is null) return NotFound();
        if (MedicalCommitteeDecisionRules.CheckEdit(report, HealthActor.Id(User)) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        await LoadFormAsync(report.MedicalRecord);
        ViewBag.ReportId = id;
        return View(MedicalCommitteeReportInput.From(report));
    }

    /// <summary>Its maker, while it is a draft. The record, the committee and the revised report stay those of the proposal.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id, MedicalCommitteeReportInput input)
    {
        var report = await db.MedicalCommitteeReports.Include(r => r.MedicalRecord).Include(r => r.Attendance)
            .AsSplitQuery().FirstOrDefaultAsync(r => r.Id == id);
        if (report?.MedicalRecord is null) return NotFound();
        var error = MedicalCommitteeDecisionRules.CheckEdit(report, HealthActor.Id(User))
            ?? (string.IsNullOrWhiteSpace(input.Findings) ? MedicalCommitteeDecisionRules.MissingFindingsMessage : null)
            ?? MedicalCommitteeDecisionRules.CheckDecisionFields(
                input.Recommendation, input.EffectiveDate, input.DutyFirstDay, input.DutyReviewDay, input.CompensationAmount, input.CompensationLegalReference);
        if (error is null && !ModelState.IsValid)
            error = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault();
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        Apply(report, input, Today);
        return await SaveAsync(id, "عُدّلت مسودة التقرير");
    }

    /// <summary>A member records his own presence and vote, once, while the report is a draft.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Attend(Guid id, bool votesFor)
    {
        var report = await db.MedicalCommitteeReports.Include(r => r.Attendance).FirstOrDefaultAsync(r => r.Id == id);
        if (report is null) return NotFound();
        var members = report.CommitteeId is Guid committeeId
            ? await db.MedicalCommitteeMembers.AsNoTracking().Where(m => m.CommitteeId == committeeId).ToListAsync()
            : [];
        var me = HealthActor.Id(User);
        if (MedicalCommitteeDecisionRules.CheckAttendance(report, members, me, HealthActor.IsClinician(User), Today) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        var member = members.First(m => m.UserId == me && MedicalCommitteeRules.IsSitting(m, Today));
        db.MedicalCommitteeAttendance.Add(new MedicalCommitteeAttendance
        {
            TenantId = report.TenantId,
            ReportId = id,
            MemberId = member.Id,
            UserId = me!.Value,
            UserName = HealthPrivacyRules.Truncate(HealthActor.Name(User), MedicalCommitteeMember.NameMaxLength),
            Present = true,
            VotesFor = votesFor,
            RecordedAt = UtcNow
        });
        // The report's own row changes too, so an attendance and the session's closing at once conflict on its token: one wins.
        report.UpdatedAt = UtcNow;
        return await SaveAsync(id, "سُجّل حضورك وصوتك", MedicalCommitteeDecisionRules.AlreadyAttendedMessage);
    }

    /// <summary>The session's closing: the quorum and the majority, or a refusal that names what is missing.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> CloseSession(Guid id)
    {
        var report = await db.MedicalCommitteeReports.Include(r => r.Attendance).FirstOrDefaultAsync(r => r.Id == id);
        if (report is null) return NotFound();
        var members = report.CommitteeId is Guid committeeId
            ? await db.MedicalCommitteeMembers.AsNoTracking().Where(m => m.CommitteeId == committeeId).ToListAsync()
            : [];
        var me = HealthActor.Id(User);
        var today = Today;
        var error = HealthActor.IsClinician(User) ? MedicalCommitteeDecisionRules.CheckCloser(report, members, me, today) : MedicalCommitteeDecisionRules.CloserMessage;
        if (error is null)
        {
            var quorum = MedicalCommitteeDecisionRules.EvaluateQuorum(members, report.Attendance, today);
            error = quorum.Missing;
        }

        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        report.Status = MedicalCommitteeReportStatus.QuorumReached;
        report.SessionClosedAt = UtcNow;
        report.SessionClosedBy = me;
        return await SaveAsync(id, "أُغلقت الجلسة باكتمال النصاب، والتقرير بانتظار اعتماد مدير الصحة المهنية");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> Approve(Guid id)
    {
        var error = await decisions.ApproveAsync(id, HealthActor.Id(User), HealthActor.Name(User), HttpContext.RequestAborted);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalCommitteeReportApproved", $"ReportId={id}");
        TempData["Success"] = "اعتُمد قرار اللجنة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> Reject(Guid id, string? reason)
    {
        var error = await decisions.RejectAsync(id, HealthActor.Id(User), HealthActor.Name(User), reason, HttpContext.RequestAborted);
        TempData[error is null ? "Success" : "Error"] = error ?? "رُفض تقرير اللجنة ولم يُنشر شيء";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static void Apply(MedicalCommitteeReport report, MedicalCommitteeReportInput input, DateOnly today)
    {
        report.CommitteeDate = input.CommitteeDate ?? today;
        report.Findings = input.Findings?.Trim();
        report.Recommendation = input.Recommendation;
        report.RelatedDocuments = input.RelatedDocuments;
        MedicalCommitteeDecisionRules.ApplyDecisionFields(
            report, input.EffectiveDate, input.DutyFirstDay, input.DutyReviewDay, input.CompensationAmount, input.CompensationLegalReference);
    }

    /// <summary>The committees this clinician sits on today and that can sit, for the proposal's form.</summary>
    private async Task LoadFormAsync(MedicalRecord record)
    {
        var me = HealthActor.Id(User) ?? Guid.Empty;
        var today = Today;
        var mine = await db.MedicalCommittees.AsNoTracking()
            .Include(c => c.Members)
            .Where(c => c.ClosedAt == null && c.Members.Any(m => m.UserId == me && m.RemovedAt == null && m.ConfirmedAt != null))
            .ToListAsync();
        ViewBag.Committees = mine.Where(c => MedicalCommitteeRules.CanSit(c, c.Members, today)).ToList();
        ViewBag.Record = record;
    }

    private async Task<IActionResult> SaveAsync(Guid id, string success, string? conflict = null)
    {
        try
        {
            await db.SaveChangesAsync();
            TempData["Success"] = success;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            TempData["Error"] = conflict ?? MedicalCommitteeDecisionService.ChangedMessage;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
