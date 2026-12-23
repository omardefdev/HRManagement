using HR.Health.Domain.Entities;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// The medical record. PLAN-78 (P-4, G-TBH-01): its create and edit take an input model — the edit never moves a record to another
/// employee and knows no consent field. A consent is recorded and withdrawn from the record's page by its own two actions, its signed
/// document registered with the file store before it is saved.
/// </summary>
public class MedicalRecordsController(
    HealthDbContext db,
    IFileReferenceClient fileRefs,
    TimeProvider clock,
    ILogger<MedicalRecordsController> logger) : Controller
{
    public const string RefusedDocumentMessage = "مرفق مرفوض: لم يقبل مخزن الملفات المستند الموقّع، ارفعه أولاً ثم أعد المحاولة.";

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, HrLocalTime.Zone));

    private async Task<IActionResult?> ForbidIfRecordEmployeeOutOfScopeAsync(Guid employeeId) =>
        await this.ForbidIfEmployeeOutOfScopeAsync(
            User,
            employeeId,
            db.EmployeeOrgUnitSnapshots,
            db.OrgUnitSnapshots);

    private async Task<IActionResult?> ForbidIfRecordOutOfScopeAsync(Guid recordId)
    {
        var employeeId = await db.MedicalRecords.AsNoTracking()
            .Where(r => r.Id == recordId)
            .Select(r => (Guid?)r.EmployeeId)
            .FirstOrDefaultAsync();
        if (employeeId is null)
            return NotFound();
        return await ForbidIfRecordEmployeeOutOfScopeAsync(employeeId.Value);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Index()
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } denied)
            return denied;

        var query = db.MedicalRecords.AsNoTracking().Where(x => !x.IsCancelled);
        if (scope.MustFilter)
        {
            var allowedEmployees = db.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value))
                .Select(e => e.EmployeeId);
            query = query.Where(r => allowedEmployees.Contains(r.EmployeeId));
        }

        return View(await query
            .OrderByDescending(x => x.UpdatedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());
    }

    /// <summary>
    /// FUN-004: non-clinical summary — no diagnosis fields.
    /// <para>
    /// Still gated: the response confirms whether a named employee has a medical record and when
    /// they were last examined, which is health information about an identified person even
    /// without a diagnosis. Leaving it open let any module user enumerate that by employee id.
    /// </para>
    /// </summary>
    [HttpGet]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Summary(Guid employeeId)
    {
        if (await ForbidIfRecordEmployeeOutOfScopeAsync(employeeId) is { } scopeDenied)
            return scopeDenied;

        var record = await db.MedicalRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.EmployeeId == employeeId && !r.IsCancelled);
        if (record is null) return NotFound();
        var consents = await db.MedicalConsents.AsNoTracking().Where(c => c.MedicalRecordId == record.Id).ToListAsync();
        return Json(new
        {
            record.Id,
            record.EmployeeId,
            HasRecord = true,
            HasActiveConsent = HealthPrivacyRules.HasActiveConsent(record, consents, UtcNow),
            record.LastExamDate
        });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public IActionResult Create() => View(new MedicalRecordCreateInput());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Create(MedicalRecordCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);
        if (await ForbidIfRecordEmployeeOutOfScopeAsync(employeeId) is { } scopeDenied)
            return scopeDenied;

        var record = new MedicalRecord { EmployeeId = employeeId };
        input.ApplyTo(record);
        db.MedicalRecords.Add(record);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء الملف الطبي";
        return RedirectToAction(nameof(Details), new { id = record.Id });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Details(Guid id)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;

        var record = await db.MedicalRecords.AsNoTracking()
            .Include(r => r.CommitteeReports)
            .Include(r => r.Consents)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == id);
        if (record is null) return NotFound();
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalRecordView", $"MedicalRecordId={id}");
        ViewBag.UtcNow = UtcNow;
        ViewBag.DefaultLastDay = HealthPrivacyRules.DefaultLastDay(Today);
        ViewBag.MaxLastDay = Today.AddYears(HealthPrivacyRules.MaxValidityYears);
        ViewBag.Today = Today;
        return View(record);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;
        var record = await db.MedicalRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (record is null) return NotFound();
        if (record.IsCancelled)
        {
            TempData["Error"] = HealthPrivacyRules.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.RecordId = id;
        ViewBag.EmployeeId = record.EmployeeId;
        return View(MedicalRecordInput.From(record));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id, MedicalRecordInput input)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;
        var record = await db.MedicalRecords.FirstOrDefaultAsync(r => r.Id == id);
        if (record is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.RecordId = id;
            ViewBag.EmployeeId = record.EmployeeId;
            return View(input);
        }

        if (record.IsCancelled)
        {
            TempData["Error"] = HealthPrivacyRules.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        input.ApplyTo(record);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الملف الطبي";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-78 (P-4): a consent with its purpose, its last day (a year by default, ten at most) and the signed document, which the file
    /// store must accept for this consent before it is saved. Its start is now. The record's other consents are not touched.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> RecordConsent(Guid id, MedicalConsentInput input)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;
        var record = await db.MedicalRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (record is null) return NotFound();
        if (record.IsCancelled)
        {
            TempData["Error"] = HealthPrivacyRules.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var error = HealthPrivacyRules.CheckConsentInput(input.Purpose, input.LastDay, input.DocumentFileId, Today);
        if (error is null && !ModelState.IsValid)
            error = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault() ?? HealthPrivacyRules.MissingPurposeMessage;
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        var consent = HealthPrivacyRules.NewConsent(
            record, input.Purpose!, input.LastDay ?? HealthPrivacyRules.DefaultLastDay(Today), input.DocumentFileId!.Value,
            HealthActor.Id(User), HealthActor.Name(User), UtcNow, HrLocalTime.Zone);
        try
        {
            await fileRefs.RegisterReferenceAsync(
                consent.DocumentFileId!.Value,
                FileReferenceClientExtensions.BuildHolderKey(
                    HrFileServices.HrHealth, nameof(MedicalConsent), consent.Id, nameof(MedicalConsent.DocumentFileId)),
                HttpContext.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "File.Storage refused the signed document of a medical consent.");
            TempData["Error"] = RefusedDocumentMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        db.MedicalConsents.Add(consent);
        await db.SaveChangesAsync();
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "ConsentRecorded", $"MedicalRecordId={id}");
        TempData["Success"] = "تم تسجيل الموافقة بمستندها الموقّع";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-78 (P-4): an active consent is withdrawn, once, with a reason. Nothing else of it changes.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> WithdrawConsent(Guid id, Guid consentId, string? reason)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;
        var consent = await db.MedicalConsents.Include(c => c.MedicalRecord).FirstOrDefaultAsync(c => c.Id == consentId && c.MedicalRecordId == id);
        if (consent is null) return NotFound();
        if (consent.MedicalRecord?.IsCancelled == true)
        {
            TempData["Error"] = HealthPrivacyRules.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var error = HealthPrivacyRules.Withdraw(consent, reason, HealthActor.Id(User), HealthActor.Name(User), UtcNow);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        SensitiveDataAudit.Log(HttpContext, "HR.Health", "ConsentWithdrawn", $"MedicalRecordId={id}");
        TempData["Success"] = "سُحبت الموافقة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        if (await ForbidIfRecordOutOfScopeAsync(id) is { } scopeDenied)
            return scopeDenied;
        var record = await db.MedicalRecords.FindAsync(id);
        if (record is null) return NotFound();
        if (record.IsCancelled)
        {
            TempData["Error"] = "السجل ملغى مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "سبب إلغاء الملف الطبي مطلوب";
            return RedirectToAction(nameof(Details), new { id });
        }
        HealthPrivacyRules.SoftCancel(record, reason);
        await db.SaveChangesAsync();
        TempData["Success"] = "أُلغي الملف الطبي بسببه، ولا يُحذف";
        return RedirectToAction(nameof(Index));
    }
}
