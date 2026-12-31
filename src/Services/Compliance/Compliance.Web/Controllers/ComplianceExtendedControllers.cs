using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Web.Models;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Web.Controllers;

public class LegalCasesController(
    ComplianceDbContext db,
    ICodeGenerationClient codeClient) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.LegalCases.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new LegalCase { Status = CaseStatus.Open });

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LegalCase model)
    {
        if (!ModelState.IsValid) return View(model);

        var (ok, caseNumber, error) = await CodeGenerationGateway.GenerateOrErrorAsync(
            codeClient, CodeGenerationRequests.LegalCase());
        if (!ok)
        {
            ModelState.AddModelError(string.Empty, error ?? "تعذّر توليد رقم القضية");
            return View(model);
        }

        model.CaseNumber = caseNumber!;
        db.LegalCases.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل القضية";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var model = await db.LegalCases.FirstOrDefaultAsync(x => x.Id == id);
        if (model is null) return NotFound();
        return View(model);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var model = await db.LegalCases.FindAsync(id);
        if (model is null) return NotFound();
        ViewBag.Case = model;
        return View(new LegalCaseInput
        {
            Subject = model.Subject,
            Parties = model.Parties,
            CourtDetails = model.CourtDetails,
            AssignedTo = model.AssignedTo
        });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, LegalCaseInput input)
    {
        var entity = await db.LegalCases.FindAsync(id);
        if (entity is null) return NotFound();

        this.KeepPicked(input, i => i.AssignedTo, entity.AssignedTo);
        if (!ModelState.IsValid)
        {
            ViewBag.Case = entity;
            return View(input);
        }

        // CaseNumber immutable (COD-001); the status has its own action (PLAN-85: this form does not carry it, and used to reset it).
        entity.Subject = input.Subject!.Trim();
        entity.Parties = input.Parties;
        entity.CourtDetails = input.CourtDetails;
        entity.AssignedTo = input.AssignedTo;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث القضية";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(
        Guid id, [HrLookup(HrLookupKind.Employee, InService = true), Display(Name = "المسند إليه")] Guid? assignedTo)
    {
        var entity = await db.LegalCases.FindAsync(id);
        if (entity is null) return NotFound();
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id });
        }

        entity.AssignedTo = assignedTo;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(Guid id, CaseStatus status)
    {
        var entity = await db.LegalCases.FindAsync(id);
        if (entity is null) return NotFound();

        entity.Status = status;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    /// <summary>
    /// PLAN-61 (§4, G-ER-03): a case's close publishes nothing. A <c>LegalCase</c> has no employee and no outcome, so the judgment it once
    /// published named nobody (an empty employee) and opened a separation for no one; linking a case to an employee and a judgment with
    /// an employment effect is ER-F's (wave 2). A judicial separation is made by hand meanwhile (type judicial, with the judgment's
    /// reference). A case already closed changes nothing.
    /// </summary>
    public async Task<IActionResult> Close(Guid id)
    {
        var model = await db.LegalCases.FindAsync(id);
        if (model is null) return NotFound();

        if (model.Status == CaseStatus.Closed)
        {
            TempData["Success"] = "القضية مغلقة مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }

        model.Status = CaseStatus.Closed;
        await db.SaveChangesAsync();

        TempData["Success"] = "تم إغلاق القضية";
        return RedirectToAction(nameof(Details), new { id });
    }
}

/// <summary>
/// PLAN-46 (section 4): an action is a draft until compliance, then the authority, approve it in HR.Core's engine; only that approval sends
/// it to payroll (<c>DisciplinaryApprovalOutcomeConsumer</c>). This controller publishes nothing, and binds no approval field.
/// </summary>
public class DisciplinaryActionsController(
    ComplianceDbContext db,
    IFileReferenceClient fileRefs,
    IHrCoreLookupClient hrCoreLookup,
    Compliance.Infrastructure.Services.DisciplinaryApprovalService approvals,
    Compliance.Infrastructure.Services.DisciplinaryDecisionService decisions,
    Compliance.Infrastructure.Services.DisciplinarySanctionResolver sanctions) : Controller
{
    public const string NotEditableMessage = "يُعدَّل الإجراء وهو مسودة أو بعد رفضه فقط.";
    public const string UnknownTypeMessage = "نوع الإجراء غير معروف.";

    private static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    public async Task<IActionResult> Index()
    {
        var items = await db.DisciplinaryActions.AsNoTracking()
            .OrderByDescending(x => x.IssuedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(items.Select(x => x.EmployeeId));
        return View(items);
    }

    public async Task<IActionResult> Create(Guid? inquiryId)
    {
        await LoadFormListsAsync(null);
        return View(new DisciplinaryActionInput { InquiryId = inquiryId, IssuedAt = DateTime.UtcNow });
    }

    /// <summary>
    /// PLAN-75 (P-4, P-9): a decision is made on a closed inquiry about its employee, which backs no other decision; the employee is the
    /// inquiry's. It is saved as a draft and submitted at once (PLAN-46); nothing reaches payroll before its approval.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DisciplinaryActionInput input)
    {
        var inquiry = input.InquiryId is Guid inquiryId
            ? await db.DisciplinaryInquiries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inquiryId)
            : null;
        if (ModelState.IsValid)
        {
            var used = inquiry is not null && await db.DisciplinaryActions.AnyAsync(a => a.InquiryId == inquiry.Id);
            if (DisciplinaryInquiryRules.CheckBacksDecision(inquiry, inquiry?.EmployeeId ?? Guid.Empty, used) is { } refusal)
                ModelState.AddModelError(nameof(input.InquiryId), refusal);
            if (DisciplinaryDecisionRules.CheckExpedited(input.ExpeditedExecution, input.ExpeditedReason) is { } expedited)
                ModelState.AddModelError(nameof(input.ExpeditedReason), expedited);
            if (await PublishedTypeAsync(input.SanctionTypeId) is null)
                ModelState.AddModelError(nameof(input.SanctionTypeId), Compliance.Infrastructure.Services.DisciplinarySanctionResolver.NotOfPublishedMessage);
        }

        if (!ModelState.IsValid)
        {
            await LoadFormListsAsync(null);
            return View(input);
        }

        var action = new DisciplinaryAction
        {
            Id = Guid.NewGuid(),
            InquiryId = inquiry!.Id,
            EmployeeId = inquiry.EmployeeId,
            // PLAN-76 (P-6): the four words follow the type (frozen again at the submission, with the employee's regime).
            SanctionTypeId = input.SanctionTypeId,
            ActionType = Compliance.Domain.Services.SanctionCatalogRules.ActionTypeOf((await PublishedTypeAsync(input.SanctionTypeId))!),
            IssuedAt = input.IssuedAt,
            Notes = input.Notes,
            ComplaintId = input.ComplaintId ?? inquiry.ComplaintId,
            ExpeditedExecution = input.ExpeditedExecution,
            ExpeditedReason = input.ExpeditedExecution ? input.ExpeditedReason!.Trim() : null,
            AppealStatus = AppealStatus.None,
            ApprovalStatus = DisciplinaryApprovalStatus.Draft,
            ApprovedBeforeEngine = false,
            IssuedBy = ServerAssignedIdentity.ResolveActorEmployeeId(User)
        };

        if (input.EvidenceFileId is Guid evidence)
        {
            try
            {
                await fileRefs.RegisterReferenceAsync(
                    evidence,
                    FileReferenceClientExtensions.BuildHolderKey(
                        HrFileServices.Compliance, nameof(DisciplinaryAction), action.Id, nameof(DisciplinaryAction.EvidenceFileId)));
            }
            catch (Exception ex)
            {
                HttpContext.RequestServices.GetRequiredService<ILogger<DisciplinaryActionsController>>()
                    .LogWarning(ex, "File.Storage refused the evidence of disciplinary action {ActionId}.", action.Id);
                ModelState.AddModelError(nameof(input.EvidenceFileId), "مرفق مرفوض (FILE-002).");
                await LoadFormListsAsync(null);
                return View(input);
            }

            action.EvidenceFileId = evidence;
        }

        db.DisciplinaryActions.Add(action);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Two decisions on one inquiry at once: the unique index keeps the first.
            db.ChangeTracker.Clear();
            ModelState.AddModelError(nameof(input.InquiryId), DisciplinaryInquiryRules.InquiryUsedMessage);
            await LoadFormListsAsync(null);
            return View(input);
        }

        // Then the submission. A failure leaves the draft, which Details submits again.
        if (ParseUserId(User) is Guid submitter)
        {
            var result = await approvals.SubmitAsync(action, submitter, await EmployeeNameAsync(action.EmployeeId), HttpContext.RequestAborted);
            if (result.Success)
                TempData["Success"] = "سُجّل الإجراء وقُدّم للاعتماد: لا أثر له قبل اعتماد سلسلته ثم تبليغه ومضي مهلة الاستئناف.";
            else
                TempData["Error"] = $"سُجّل الإجراء مسودةً ولم يُقدَّم: {result.Error}";
        }
        else
        {
            TempData["Error"] = "سُجّل الإجراء مسودةً؛ تعذّر تحديد مقدّم الطلب.";
        }

        return RedirectToAction(nameof(Details), new { id = action.Id });
    }

    /// <summary>The closed inquiries that back no decision yet (and the one <paramref name="current"/> names), and the open complaints.</summary>
    private async Task LoadFormListsAsync(Guid? current)
    {
        var used = db.DisciplinaryActions.Where(a => a.InquiryId != null).Select(a => a.InquiryId);
        var inquiries = await db.DisciplinaryInquiries.AsNoTracking()
            .Where(i => i.Status == DisciplinaryInquiryStatus.Closed && (i.Id == current || !used.Contains(i.Id)))
            .OrderByDescending(i => i.ClosedAt)
            .Take(SearchFilterBase.LookupMaxPageSize)
            .ToListAsync();
        var names = await ResolveEmployeeNamesAsync(inquiries.Select(i => i.EmployeeId));
        ViewBag.Inquiries = new SelectList(
            inquiries.Select(i => new { i.Id, Label = $"{i.Subject} — {names.GetValueOrDefault(i.EmployeeId, "غير متاح")}" }), "Id", "Label");
        ViewBag.Complaints = new SelectList(db.Complaints.AsNoTracking().Where(c => !c.IsCancelled).OrderByDescending(c => c.CreatedAt).Take(SearchFilterBase.LookupMaxPageSize).ToList(), "Id", "Subject");
        // PLAN-76 (P-6): the types of the published catalogues of the agency; the submission takes the one of the employee's regime only.
        var types = await sanctions.PublishedTypesAsync(decisions.Today());
        ViewBag.SanctionTypes = new SelectList(
            types.Select(t => new { t.Type.Id, Label = Compliance.Infrastructure.Services.DisciplinarySanctionResolver.Label(t.Version, t.Type) }), "Id", "Label");
    }

    /// <summary>A type of a published version that may serve a decision today (lab only under the two seed profiles), or null.</summary>
    private async Task<DisciplinarySanctionType?> PublishedTypeAsync(Guid? typeId)
    {
        if (typeId is not Guid id)
            return null;
        var type = await db.DisciplinarySanctionTypes.AsNoTracking().Include(t => t.CatalogVersion)
            .FirstOrDefaultAsync(t => t.Id == id && t.CatalogVersion!.State == CatalogVersionState.Published);
        return type is not null && sanctions.Serves(type.CatalogVersion!, type, decisions.Today()) ? type : null;
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(Guid id)
    {
        var action = await db.DisciplinaryActions.FindAsync(id);
        if (action is null) return NotFound();
        if (ParseUserId(User) is not Guid submitter) return Forbid();

        var result = await approvals.SubmitAsync(action, submitter, await EmployeeNameAsync(action.EmployeeId), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = result.Finished ? "انتهى اعتماد هذا الإجراء سابقاً وطُبّقت نتيجته." : "قُدّم الإجراء للاعتماد.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(Guid id, string? reason)
    {
        var action = await db.DisciplinaryActions.FindAsync(id);
        if (action is null) return NotFound();

        var result = await approvals.WithdrawAsync(
            action, ParseUserId(User), string.IsNullOrWhiteSpace(reason) ? "سحب الإجراء التأديبي" : reason.Trim(), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = "سُحب الإجراء وعاد مسودة.";
        else
            TempData["Error"] = result.Error ?? "انتهى الاعتماد قبل السحب وطُبّقت نتيجته.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<string?> EmployeeNameAsync(Guid employeeId)
    {
        var name = (await ResolveEmployeeNamesAsync([employeeId])).GetValueOrDefault(employeeId);
        return name == "غير متاح" ? null : name;
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var model = await db.DisciplinaryActions
            .Include(x => x.Complaint)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (model is null) return NotFound();
        ViewBag.EmployeeName = (await ResolveEmployeeNamesAsync([model.EmployeeId]))
            .GetValueOrDefault(model.EmployeeId, "غير متاح");
        // PLAN-75 (P-4): the inquiry the decision rests on; (P-7, P-8) its notification, window and appeal.
        ViewBag.Inquiry = model.InquiryId is Guid inquiryId
            ? await db.DisciplinaryInquiries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inquiryId)
            : null;
        ViewBag.Appeal = await db.DisciplinaryAppeals.AsNoTracking().FirstOrDefaultAsync(a => a.DisciplinaryActionId == id);
        ViewBag.Today = decisions.Today();
        // PLAN-76 (P-6): the frozen sanction (and the standing one after a «modified» appeal); before the submission, the chosen type.
        ViewBag.Snapshot = Compliance.Domain.Services.SanctionEffectSnapshot.FromJson(model.EffectSnapshotJson);
        ViewBag.EffectiveSnapshot = Compliance.Domain.Services.SanctionEffectSnapshot.FromJson(model.EffectiveSnapshotJson);
        ViewBag.ChosenType = model.EffectSnapshotJson is null && model.SanctionTypeId is Guid chosen
            ? await db.DisciplinarySanctionTypes.AsNoTracking().Where(t => t.Id == chosen).Select(t => t.NameAr).FirstOrDefaultAsync()
            : null;
        return View(model);
    }

    private async Task<Dictionary<Guid, string>> ResolveEmployeeNamesAsync(IEnumerable<Guid> ids)
    {
        var result = ids.Distinct().ToDictionary(id => id, _ => "غير متاح");
        try
        {
            foreach (var row in await hrCoreLookup.GetEmployeesByIdsAsync(result.Keys.ToList()))
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<DisciplinaryActionsController>>()
                .LogWarning(ex, "Employee name lookup failed for disciplinary actions.");
        }
        return result;
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var model = await db.DisciplinaryActions.FindAsync(id);
        if (model is null) return NotFound();
        if (model.AppealStatus != AppealStatus.None || !DisciplinaryWorkflowRules.CanEdit(model.ApprovalStatus))
        {
            TempData["Error"] = NotEditableMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        await LoadFormListsAsync(model.InquiryId);
        ViewBag.ActionId = model.Id;
        ViewBag.EmployeeName = await EmployeeNameAsync(model.EmployeeId) ?? "غير متاح";
        return View(new DisciplinaryActionInput
        {
            InquiryId = model.InquiryId,
            SanctionTypeId = model.SanctionTypeId,
            IssuedAt = model.IssuedAt,
            Notes = model.Notes,
            ComplaintId = model.ComplaintId,
            EvidenceFileId = model.EvidenceFileId,
            ExpeditedExecution = model.ExpeditedExecution,
            ExpeditedReason = model.ExpeditedReason
        });
    }

    /// <summary>
    /// PLAN-75 (P-4, P-9): a draft or a rejected decision changes its type, date, notes, complaint and inquiry — a closed inquiry about the
    /// same employee that backs no other decision. Its employee never changes.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DisciplinaryActionInput input)
    {
        var entity = await db.DisciplinaryActions.FindAsync(id);
        if (entity is null) return NotFound();
        // PLAN-46: an action that is pending, approved or published keeps its employee and type.
        if (entity.AppealStatus != AppealStatus.None || !DisciplinaryWorkflowRules.CanEdit(entity.ApprovalStatus))
        {
            TempData["Error"] = NotEditableMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var inquiry = input.InquiryId is Guid inquiryId
            ? await db.DisciplinaryInquiries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inquiryId)
            : null;
        if (ModelState.IsValid)
        {
            var used = inquiry is not null && await db.DisciplinaryActions.AnyAsync(a => a.InquiryId == inquiry.Id && a.Id != id);
            if (DisciplinaryInquiryRules.CheckBacksDecision(inquiry, entity.EmployeeId, used) is { } refusal)
                ModelState.AddModelError(nameof(input.InquiryId), refusal);
            if (DisciplinaryDecisionRules.CheckExpedited(input.ExpeditedExecution, input.ExpeditedReason) is { } expedited)
                ModelState.AddModelError(nameof(input.ExpeditedReason), expedited);
            if (await PublishedTypeAsync(input.SanctionTypeId) is null)
                ModelState.AddModelError(nameof(input.SanctionTypeId), Compliance.Infrastructure.Services.DisciplinarySanctionResolver.NotOfPublishedMessage);
        }

        if (!ModelState.IsValid)
        {
            await LoadFormListsAsync(entity.InquiryId);
            ViewBag.ActionId = entity.Id;
            ViewBag.EmployeeName = await EmployeeNameAsync(entity.EmployeeId) ?? "غير متاح";
            return View(input);
        }

        entity.InquiryId = inquiry!.Id;
        entity.SanctionTypeId = input.SanctionTypeId;
        entity.ActionType = Compliance.Domain.Services.SanctionCatalogRules.ActionTypeOf((await PublishedTypeAsync(input.SanctionTypeId))!);
        entity.IssuedAt = input.IssuedAt;
        entity.Notes = input.Notes;
        entity.ComplaintId = input.ComplaintId;
        entity.ExpeditedExecution = input.ExpeditedExecution;
        entity.ExpeditedReason = input.ExpeditedExecution ? input.ExpeditedReason!.Trim() : null;
        // PLAN-75 (review): an edited decision is never approved by an instance started for its earlier content (a start whose answer was
        // lost leaves the draft with its number unspent): the next submission takes a new number, so a new instance.
        entity.SubmissionNo += 1;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            TempData["Error"] = DisciplinaryInquiryRules.InquiryUsedMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم تحديث الإجراء";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-75 (P-7, D-75-3): the notification of an approved decision — its day (not after today, not before the approval), its method, the
    /// acknowledgement or the refusal with two witnesses, and its document. It stores the appeal's deadline. It publishes nothing.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Notify(Guid id, DisciplinaryNotificationInput input)
    {
        var action = await db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == id);
        if (action is null) return NotFound();
        if (!ModelState.IsValid || input.NotifiedOn is not DateOnly notifiedOn)
        {
            TempData["Error"] = FirstError() ?? "تاريخ التبليغ مطلوب";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await decisions.NotifyAsync(action, new Compliance.Infrastructure.Services.DisciplinaryNotificationRequest(
            notifiedOn, input.Method, input.Refused, input.WitnessOne, input.WitnessTwo, input.DocumentFileId), ParseUserId(User), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = "سُجّل التبليغ: بدأت مهلة الاستئناف.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-75 (P-8): an appeal, recorded by compliance for the employee, for a notified decision on or before its deadline. The flag and the
    /// free text of PLAN-46 are no longer written. It publishes nothing; the authority decides it on its own page.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Appeal(Guid id, DisciplinaryAppealInput input)
    {
        var action = await db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == id);
        if (action is null) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = FirstError() ?? DisciplinaryDecisionRules.AppealGroundsMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await decisions.RecordAppealAsync(action, new Compliance.Infrastructure.Services.DisciplinaryAppealRequest(
            input.Appellant, input.RepresentativeName, input.RepresentationProofFileId, input.Grounds), ParseUserId(User), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = "سُجّل الاستئناف: يبتّ فيه صاحب السلطة التأديبية ممن لم يشارك في القرار.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private string? FirstError() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
}

public class AuditFindingsController(ComplianceDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.AuditFindings.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new AuditFindingInput { Status = FindingStatus.Open, Severity = FindingSeverity.Medium });

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AuditFindingInput input)
    {
        if (!ModelState.IsValid) return View(input);
        db.AuditFindings.Add(new AuditFinding
        {
            Description = input.Description,
            Severity = input.Severity,
            Recommendation = input.Recommendation,
            Status = input.Status
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الملاحظة الرقابية";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var model = await db.AuditFindings
            .Include(x => x.Recommendations)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (model is null) return NotFound();
        return View(model);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var model = await db.AuditFindings.FindAsync(id);
        if (model is null) return NotFound();
        return View(new AuditFindingInput
        {
            Description = model.Description,
            Severity = model.Severity,
            Recommendation = model.Recommendation,
            Status = model.Status
        });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, AuditFindingInput input)
    {
        var entity = await db.AuditFindings.FindAsync(id);
        if (entity is null) return NotFound();
        if (!ModelState.IsValid) return View(input);

        entity.Description = input.Description;
        entity.Severity = input.Severity;
        entity.Recommendation = input.Recommendation;
        entity.Status = input.Status;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الملاحظة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Mitigate(Guid id)
    {
        var entity = await db.AuditFindings.FindAsync(id);
        if (entity is null) return NotFound();

        entity.Status = FindingStatus.Mitigated;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تخفيف الملاحظة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseItem(Guid id)
    {
        var entity = await db.AuditFindings.FindAsync(id);
        if (entity is null) return NotFound();

        entity.Status = FindingStatus.Closed;
        entity.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إغلاق الملاحظة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateReferral(Guid id)
    {
        var finding = await db.AuditFindings.FindAsync(id);
        if (finding is null) return NotFound();

        var referral = new LegalReferral
        {
            Id = Guid.NewGuid(),
            OriginatingUnit = null,
            ReferredTo = "الشؤون القانونية",
            ReferralDate = DateTime.UtcNow,
            Documents = finding.Description
        };
        db.LegalReferrals.Add(referral);
        await db.SaveChangesAsync();
        TempData["Success"] = "تمت الإحالة القانونية";
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class LegalReferralsController(ComplianceDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.LegalReferrals.AsNoTracking().OrderByDescending(x => x.ReferralDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new LegalReferral { ReferralDate = DateTime.UtcNow });

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LegalReferral model)
    {
        if (!ModelState.IsValid) return View(model);
        model.Id = Guid.NewGuid();
        db.LegalReferrals.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الإحالة";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var model = await db.LegalReferrals.FirstOrDefaultAsync(x => x.Id == id);
        if (model is null) return NotFound();
        return View(model);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var model = await db.LegalReferrals.FindAsync(id);
        if (model is null) return NotFound();
        return View(model);
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, LegalReferral model)
    {
        var entity = await db.LegalReferrals.FindAsync(id);
        if (entity is null) return NotFound();

        entity.OriginatingUnit = model.OriginatingUnit;
        entity.ReferredTo = model.ReferredTo;
        entity.ReferralDate = model.ReferralDate;
        entity.Documents = model.Documents;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الإحالة";
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class ComplianceRecommendationsController(ComplianceDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.ComplianceRecommendations.AsNoTracking().OrderBy(x => x.DueDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create()
    {
        ViewBag.Findings = new SelectList(db.AuditFindings.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.LookupMaxPageSize).ToList(), "Id", "Description");
        return View(new ComplianceRecommendation());
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ComplianceRecommendation model)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Findings = new SelectList(db.AuditFindings.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.LookupMaxPageSize).ToList(), "Id", "Description");
            return View(model);
        }
        db.ComplianceRecommendations.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل التوصية";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var model = await db.ComplianceRecommendations
            .Include(x => x.Finding)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (model is null) return NotFound();
        return View(model);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var model = await db.ComplianceRecommendations.FindAsync(id);
        if (model is null) return NotFound();
        ViewBag.Findings = new SelectList(db.AuditFindings.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.LookupMaxPageSize).ToList(), "Id", "Description");
        return View(model);
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ComplianceRecommendation model)
    {
        var entity = await db.ComplianceRecommendations.FindAsync(id);
        if (entity is null) return NotFound();

        entity.FindingId = model.FindingId;
        entity.RecommendedAction = model.RecommendedAction;
        entity.DueDate = model.DueDate;
        entity.ResponsibleUnitId = model.ResponsibleUnitId;
        entity.Status = model.Status;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث التوصية";
        return RedirectToAction(nameof(Details), new { id });
    }
}
