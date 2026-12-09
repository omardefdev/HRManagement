using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Middleware;
using HR.Core.Infrastructure.Services.Recruitment;
using HR.Core.Web.Services;
using HR.Core.Web.ViewModels;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Core.Web.Controllers;

[AllowAnonymous]
[Route("")]
[PublicPortalOnly]
[OrgScopeNotApplicable("the public careers portal: anonymous candidates, published postings only")]
public class PublicCareersController(
    HRCoreDbContext db,
    ICodeGenerator codeGenerator,
    RecruitmentApplicationIntakeService intake,
    UnifiedIntakeService unifiedIntake,
    CandidatePublicStatusService publicStatus,
    CandidateDocumentService candidateDocuments,
    IOptions<RecruitmentOptions> recruitmentOptions,
    HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService competitionIntake,
    HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionResultsService competitionResults) : Controller
{
    [HttpGet("")]
    [HttpGet("index")]
    public async Task<IActionResult> Index()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // PLAN-69 (P-7): the listing spans the agencies: the declared public scope, row-level security admitting only what
        // careers_public_read publishes (the funded position, which the page never showed, is no longer loaded).
        using var publicScope = TenantIdFlow.EnterPublicScope();
        var postings = await PublicPostings()
            .Include(p => p.Requisition)
            .Where(p => p.IsPublished && (p.ClosingDate == null || p.ClosingDate >= today))
            .Where(p => p.RequisitionId == null || (p.Requisition!.Status == RequisitionStatus.Published))
            .OrderByDescending(p => p.CreatedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .AsNoTracking()
            .ToListAsync();
        return View(postings);
    }

    // Guid-constrained: an unconstrained "{id}" captured every single-segment HR.Core URL (e.g. /WorkInbox, /RecruitmentAppeals).
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id)
    {
        // PLAN-69 (P-7): the posting is found in the public scope; its page is built inside the posting's agency.
        PublicJobPosting? posting;
        using (TenantIdFlow.EnterPublicScope())
        {
            posting = await PublicPostings()
                .Include(p => p.Requisition)
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id);
        }
        if (posting is null)
            return NotFound();

        // HCM-031: a competition is announced by one posting; its page carries the lines and the preference form (also once its
        // intake closed and the posting was unpublished: the competition page stays public).
        if (posting.RequisitionId is null)
        {
            Guid? competitionId;
            using (TenantIdFlow.EnterPublicScope())
                competitionId = await competitionIntake.CompetitionIdForPostingAsync(posting.Id);
            if (competitionId is Guid announced)
                return RedirectToAction(nameof(Competition), new { id = announced });
        }

        // HCM-026: a posting whose intake was closed by the job stays viewable (with a notice) while selection continues.
        var intakeClosed = posting.Requisition?.IntakeClosedAt is not null
            || posting.ClosingDate < DateOnly.FromDateTime(DateTime.UtcNow);
        if (!ShownOnItsPage(posting, DateOnly.FromDateTime(DateTime.UtcNow)))
            return NotFound();
        using var inAgency = TenantIdFlow.EnterAgencyOf(posting.TenantId);

        await PopulateDetailsAsync(posting, new CitizenApplicationApplyViewModel { PublicJobPostingId = id }, intakeClosed);
        return View(posting);
    }

    [HttpPost("apply")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PublicCareersRateLimitExtensions.PolicyName)]
    public async Task<IActionResult> Apply(CitizenApplicationApplyViewModel vm)
    {
        if (!string.IsNullOrWhiteSpace(vm.Website))
        {
            TempData["Error"] = "تعذر معالجة الطلب.";
            return RedirectToAction(nameof(Index));
        }

        // PLAN-69 (P-7): the posting is found in the public scope; the application is checked and written inside its agency.
        PublicJobPosting? posting;
        using (TenantIdFlow.EnterPublicScope())
        {
            posting = await PublicPostings()
                .Include(p => p.Requisition)
                .FirstOrDefaultAsync(p => p.Id == vm.PublicJobPostingId);
        }
        if (posting is null || !posting.IsPublished || !IsCareersVisible(posting))
        {
            TempData["Error"] = "الإعلان غير متاح للتقديم";
            return RedirectToAction(nameof(Index));
        }
        using var inAgency = TenantIdFlow.EnterAgencyOf(posting.TenantId);

        // HCM-031: a competition posting is applied to with line preferences on its own page, never as a legacy posting.
        if (posting.RequisitionId is null && await competitionIntake.CompetitionIdForPostingAsync(posting.Id) is Guid postedCompetitionId)
            return RedirectToAction(nameof(Competition), new { id = postedCompetitionId });

        var nationalIdHash = PiiMask.Sha256Hex(vm.NationalId.Trim());

        if (posting.RequisitionId is Guid requisitionId)
        {
            var validationError = await intake.ValidatePublishedRequisitionAsync(
                requisitionId, posting.ClosingDate, forPublicPortal: true);
            if (validationError is not null)
            {
                TempData["Error"] = validationError;
                return RedirectToAction(nameof(Index));
            }

            // HCM-030 (A2): also refuse when the person already has an open application on the requisition through
            // another channel (HR-entered or internal).
            if (await intake.HasDuplicateCitizenApplicationAsync(
                    vm.NationalId, requisitionId, nationalIdHash, forPublicPortal: true)
                || await unifiedIntake.HasOpenApplicationAsync(
                    requisitionId, vm.NationalId, nationalIdHash, forPublicPortal: true))
            {
                TempData["Error"] = "تم تقديم طلب سابق لنفس الوظيفة بهذا الرقم الوطني.";
                return RedirectToAction(nameof(Details), new { id = posting.Id });
            }
        }

        // HCM-030 (D1): profile checks (all fields optional).
        await ValidateProfileAsync(vm, posting.TenantId);

        // COM-030 (F2): contact (normalized) and the status-notification consent.
        var contact = ValidateContact(vm, requisitionLinked: posting.Requisition is not null);

        // HCM-030 (E5): attachments, requisition-linked postings only (a legacy posting has no recruitment application to
        // hold them, so its form shows no file inputs). Checked locally before anything is relayed.
        IReadOnlyList<(string DocumentType, IFormFile File, string FieldName)> attached =
            posting.Requisition is null ? [] : vm.AttachedFiles();
        IReadOnlyList<PreparedCandidateFile> prepared = [];
        if (attached.Count > 0)
        {
            var outcome = await CandidateDocumentFileValidator.PrepareAsync(
                attached.Select(a => new CandidateDocumentFileValidator.Input(a.DocumentType, a.File, a.FieldName)).ToList(),
                recruitmentOptions.Value.CandidateDocuments);
            foreach (var (field, error) in outcome.Errors)
                ModelState.AddModelError(field, error);
            prepared = outcome.Files;
        }

        if (!ModelState.IsValid)
        {
            await PopulateDetailsAsync(posting, vm, intakeClosed: false);
            return View("Details", posting);
        }

        // Upload before anything is staged (the code generator below saves this context): if File.Storage cannot take
        // every file, the apply fails as a whole and nothing is saved. Files stored before the failure stay unreferenced
        // (Pending) in File.Storage.
        IReadOnlyList<(PreparedCandidateFile File, CandidateDocumentUploadResult.Uploaded Upload)> uploads = [];
        if (prepared.Count > 0)
        {
            var uploaded = await candidateDocuments.UploadAllAsync(posting.TenantId, prepared);
            if (uploaded is null)
            {
                ModelState.AddModelError(string.Empty, CandidateDocumentService.UploadFailedMessage);
                await PopulateDetailsAsync(posting, vm, intakeClosed: false);
                return View("Details", posting);
            }
            uploads = uploaded;
        }

        var model = new CitizenApplication
        {
            TenantId = posting.TenantId,
            PublicJobPostingId = vm.PublicJobPostingId,
            RequisitionId = posting.RequisitionId,
            FullName = vm.FullName,
            NationalId = vm.NationalId.Trim(),
            NationalIdHash = nationalIdHash,
            Phone = contact.Phone,
            Email = contact.Email,
            NotificationChannel = contact.Channel,
            NotificationConsentAt = contact.Channel is null ? null : DateTime.UtcNow,
            CoverNote = vm.CoverNote,
            EducationLevelCode = vm.EducationLevelCode?.ToUpperInvariant(),
            Specialization = string.IsNullOrWhiteSpace(vm.Specialization) ? null : vm.Specialization.Trim(),
            GraduationYear = vm.GraduationYear,
            YearsOfExperience = vm.YearsOfExperience,
            BirthDate = vm.BirthDate,
            ReferenceNumber = await CitizenReferenceAsync(),
            Status = CitizenApplicationStatus.Received,
            SubmittedAt = DateTime.UtcNow
        };
        db.CitizenApplications.Add(model);

        // HCM-030 (A2): a requisition-linked application enters the recruitment path at Submitted in the same save.
        // Legacy postings (no requisition) keep the citizen row only.
        if (posting.Requisition is not null)
        {
            var application = unifiedIntake.CreateFromCitizen(
                model, posting.Requisition, uploads.Select(u => u.File.DocumentType));
            // HCM-030 (E3/E5): documents and their File.Storage reference registrations, in the same save.
            candidateDocuments.Stage(
                posting.TenantId, application.Id, model.Id, uploads, CandidateDocument.UploadedByCandidate);
        }
        await db.SaveChangesAsync();

        TempData["Reference"] = model.ReferenceNumber;
        return RedirectToAction(nameof(Submitted));
    }

    /// <summary>HCM-031 (PLAN-31, P2): competition announcement — lines, closing date, «شروط التقديم» and the preference form.</summary>
    [HttpGet("competitions/{id:guid}")]
    public async Task<IActionResult> Competition(Guid id)
    {
        // PLAN-69 (P-7): the competition and its lines in the public scope (careers_public_read); the form's own data (document
        // types, qualifications) inside the competition's agency.
        HR.Core.Infrastructure.Services.Recruitment.Competitions.PublicCompetitionView? view;
        using (TenantIdFlow.EnterPublicScope())
            view = await competitionIntake.GetPublicAsync(id);
        if (view is null)
            return NotFound();
        using var inAgency = TenantIdFlow.EnterAgencyOf(view.Competition.TenantId);
        await PopulateCompetitionAsync(view, new CompetitionApplyViewModel { CompetitionId = id });
        return View(view);
    }

    /// <summary>
    /// HCM-031 (PLAN-31, P2): apply to a competition with ordered line preferences — the PLAN-30 pipeline (profile,
    /// contact and consent, documents relayed to File.Storage before anything is staged), then one competition
    /// application (<c>RequisitionId</c> null) linked from the citizen row, in one save.
    /// </summary>
    [HttpPost("competitions/apply")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PublicCareersRateLimitExtensions.PolicyName)]
    public async Task<IActionResult> ApplyCompetition(CompetitionApplyViewModel vm)
    {
        if (!string.IsNullOrWhiteSpace(vm.Website))
        {
            TempData["Error"] = "تعذر معالجة الطلب.";
            return RedirectToAction(nameof(Index));
        }

        // PLAN-69 (P-7): the competition is found in the public scope; the application is checked and written inside its agency.
        HR.Core.Infrastructure.Services.Recruitment.Competitions.PublicCompetitionView? view;
        using (TenantIdFlow.EnterPublicScope())
            view = await competitionIntake.GetPublicAsync(vm.CompetitionId);
        using var inAgency = view is null ? null : TenantIdFlow.EnterAgencyOf(view.Competition.TenantId);
        var competition = view is null ? null : await competitionIntake.LoadForIntakeAsync(vm.CompetitionId, forPublicPortal: true);
        if (view is null || competition is null)
        {
            TempData["Error"] = HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService.NotAvailableMessage;
            return RedirectToAction(nameof(Index));
        }
        var intakeError = HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService.IntakeError(
            competition, DateOnly.FromDateTime(DateTime.UtcNow));
        if (intakeError is not null)
        {
            TempData["Error"] = intakeError;
            return RedirectToAction(nameof(Competition), new { id = competition.Id });
        }

        var nationalIdHash = PiiMask.Sha256Hex(vm.NationalId.Trim());
        if (await competitionIntake.HasApplicationAsync(competition.TenantId, competition.Id, nationalIdHash, forPublicPortal: true))
        {
            TempData["Error"] = HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService.DuplicateMessage;
            return RedirectToAction(nameof(Competition), new { id = competition.Id });
        }

        var preferenceError = HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService.ValidatePreferences(
            competition, competition.Lines.Select(l => l.Id).ToList(), vm.Preferences, out var orderedLines);
        if (preferenceError is not null)
            ModelState.AddModelError("Preferences", preferenceError);

        await ValidateProfileAsync(vm, competition.TenantId);
        var contact = ValidateContact(vm, requisitionLinked: true);

        IReadOnlyList<(string DocumentType, IFormFile File, string FieldName)> attached = vm.AttachedFiles();
        IReadOnlyList<PreparedCandidateFile> prepared = [];
        if (attached.Count > 0)
        {
            var outcome = await CandidateDocumentFileValidator.PrepareAsync(
                attached.Select(a => new CandidateDocumentFileValidator.Input(a.DocumentType, a.File, a.FieldName)).ToList(),
                recruitmentOptions.Value.CandidateDocuments);
            foreach (var (field, error) in outcome.Errors)
                ModelState.AddModelError(field, error);
            prepared = outcome.Files;
        }

        if (!ModelState.IsValid)
        {
            await PopulateCompetitionAsync(view, vm);
            return View("Competition", view);
        }

        IReadOnlyList<(PreparedCandidateFile File, CandidateDocumentUploadResult.Uploaded Upload)> uploads = [];
        if (prepared.Count > 0)
        {
            var uploaded = await candidateDocuments.UploadAllAsync(competition.TenantId, prepared);
            if (uploaded is null)
            {
                ModelState.AddModelError(string.Empty, CandidateDocumentService.UploadFailedMessage);
                await PopulateCompetitionAsync(view, vm);
                return View("Competition", view);
            }
            uploads = uploaded;
        }

        var model = new CitizenApplication
        {
            TenantId = competition.TenantId,
            PublicJobPostingId = competition.PublicJobPostingId!.Value,
            RequisitionId = null,
            FullName = vm.FullName,
            NationalId = vm.NationalId.Trim(),
            NationalIdHash = nationalIdHash,
            Phone = contact.Phone,
            Email = contact.Email,
            NotificationChannel = contact.Channel,
            NotificationConsentAt = contact.Channel is null ? null : DateTime.UtcNow,
            CoverNote = vm.CoverNote,
            EducationLevelCode = vm.EducationLevelCode?.ToUpperInvariant(),
            Specialization = string.IsNullOrWhiteSpace(vm.Specialization) ? null : vm.Specialization.Trim(),
            GraduationYear = vm.GraduationYear,
            YearsOfExperience = vm.YearsOfExperience,
            BirthDate = vm.BirthDate,
            ReferenceNumber = await CitizenReferenceAsync(),
            Status = CitizenApplicationStatus.Received,
            SubmittedAt = DateTime.UtcNow
        };
        db.CitizenApplications.Add(model);
        var application = competitionIntake.CreateFromCitizen(model, competition, orderedLines, uploads.Select(u => u.File.DocumentType));
        candidateDocuments.Stage(competition.TenantId, application.Id, model.Id, uploads, CandidateDocument.UploadedByCandidate);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // A concurrent second application of the same person (unique (TenantId, CompetitionId, NationalIdHash)).
            TempData["Error"] = HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService.DuplicateMessage;
            return RedirectToAction(nameof(Competition), new { id = competition.Id });
        }

        TempData["Reference"] = model.ReferenceNumber;
        return RedirectToAction(nameof(Submitted));
    }

    /// <summary>
    /// HCM-031 (PLAN-31, AC-HCM-31d): the published results — exam number and outcome only (no names, no scores), with the
    /// publication date and the objection deadline. Score, rank and outcome per candidate are on /careers/my after OTP.
    /// </summary>
    [HttpGet("competitions/{id:guid}/results")]
    public async Task<IActionResult> CompetitionResults(Guid id, int page = 1)
    {
        // PLAN-69 (P-7): the published results in the public scope (careers_public_read).
        using var publicScope = TenantIdFlow.EnterPublicScope();
        var view = await competitionResults.GetPublicAsync(id, page, publicChannelOnly: true);
        return view is null ? NotFound() : View(view);
    }

    [HttpGet("competitions/{id:guid}/results.pdf")]
    public async Task<IActionResult> CompetitionResultsPdf(Guid id)
    {
        using var publicScope = TenantIdFlow.EnterPublicScope();
        var view = await competitionResults.GetPublicAsync(id, 1, publicChannelOnly: true);
        if (view is null)
            return NotFound();
        var rows = await competitionResults.GetPublicRowsAsync(view.Competition.TenantId, view.Version.Id);
        return File(CompetitionResultsDocument.Generate(view.Competition, view.Version, rows, view.ObjectionDeadlineUtc),
            "application/pdf", $"results-{view.Competition.Number}.pdf");
    }

    /// <summary>
    /// The confirmation page of both apply paths. FIX-CAREERS-REF: the reference number arrives once, in the flash message
    /// written by <see cref="Apply"/> or <see cref="ApplyCompetition"/>; reading it here ends it, so a reload, an expired cookie or
    /// a direct visit has none and the page says so. The number never goes into a URL or a log.
    /// </summary>
    [HttpGet("submitted")]
    public IActionResult Submitted(
        [FromServices] IOptions<HRManagement.ServiceDefaults.Notifications.CandidateNotificationOptions> candidateMessages)
    {
        ViewBag.Reference = TempData["Reference"] as string;
        // The page promises a message with the number only when a provider can send one (not Provider=None, the demo's setting).
        ViewBag.CandidateMessagesConfigured =
            candidateMessages.Value.ProviderKind != HRManagement.ServiceDefaults.Notifications.CandidateNotificationProvider.None;
        return View();
    }

    [HttpGet("track")]
    public IActionResult Track() => View();

    [HttpPost("track")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PublicCareersRateLimitExtensions.PolicyName)]
    public async Task<IActionResult> Track(string? referenceNumber, string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(referenceNumber) || string.IsNullOrWhiteSpace(nationalId))
        {
            ViewBag.NotFound = true;
            return View();
        }

        var hash = PiiMask.Sha256Hex(nationalId.Trim());
        var nid = nationalId.Trim();
        // PLAN-69 (P-7): the reference carries no agency; it is looked for inside each agency in turn, and the status is read inside
        // the agency of the row found.
        var application = await HR.Core.Infrastructure.Services.Recruitment.CitizenReferenceLookup.FindAsync(db, a =>
            a.ReferenceNumber == referenceNumber
            && (a.NationalIdHash == hash || a.NationalId == nid));

        if (application is null)
        {
            ViewBag.NotFound = true;
            return View();
        }

        using var inAgency = TenantIdFlow.EnterAgencyOf(application.TenantId);

        // HCM-030 (B3): a linked application shows its real public status; legacy rows keep the citizen status.
        // HCM-030 (PLAN-30 I): this lookup needs no one-time code, so it shows the public status label only; the timeline,
        // interviews, offer terms and the candidate actions (offer reply, withdraw, appeal) are on /careers/my.
        if (application.PromotedRecruitmentApplicationId is Guid appId)
            ViewBag.PublicView = await publicStatus.GetViewAsync(appId, forPublicPortal: true);
        return View("TrackResult", application);
    }

    [HttpGet("privacy")]
    public IActionResult Privacy() => View();

    /// <summary>HCM-030 (D1): profile checks (all fields optional); errors go to ModelState.</summary>
    private async Task ValidateProfileAsync(CitizenApplicationApplyViewModel vm, Guid tenantId)
    {
        var qualifications = await unifiedIntake.GetQualificationOptionsAsync(tenantId);
        vm.EducationLevelCode = string.IsNullOrWhiteSpace(vm.EducationLevelCode) ? null : vm.EducationLevelCode.Trim();
        if (vm.EducationLevelCode is not null
            && !qualifications.Any(q => string.Equals(q.Code, vm.EducationLevelCode, StringComparison.OrdinalIgnoreCase)))
            ModelState.AddModelError(nameof(vm.EducationLevelCode), "المؤهل العلمي غير صالح.");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (vm.GraduationYear > today.Year)
            ModelState.AddModelError(nameof(vm.GraduationYear), "سنة التخرج لا يمكن أن تكون في المستقبل.");
        if (vm.BirthDate is DateOnly birthDate
            && RecruitmentEligibilityRules.AgeOn(birthDate, today) is < CitizenApplicationApplyViewModel.MinApplicantAge
                or > CitizenApplicationApplyViewModel.MaxApplicantAge)
            ModelState.AddModelError(nameof(vm.BirthDate), "تاريخ الميلاد غير صالح.");
    }

    /// <summary>HCM-031: competition page data (apply form, qualifications, document limits).</summary>
    private async Task PopulateCompetitionAsync(
        HR.Core.Infrastructure.Services.Recruitment.Competitions.PublicCompetitionView view,
        CompetitionApplyViewModel applyModel)
    {
        ViewBag.ApplyModel = applyModel;
        ViewBag.Qualifications = await unifiedIntake.GetQualificationOptionsAsync(view.Competition.TenantId);
        ViewBag.DocumentLimits = recruitmentOptions.Value.CandidateDocuments;
    }

    /// <summary>Details view data: apply form, intake state and (HCM-030 D1/D2) qualifications and criteria labels.</summary>
    private async Task PopulateDetailsAsync(PublicJobPosting posting, CitizenApplicationApplyViewModel applyModel, bool intakeClosed)
    {
        ViewBag.IntakeClosed = intakeClosed;
        ViewBag.ApplyModel = applyModel;
        ViewBag.IsLegacyPosting = posting.RequisitionId is null;
        ViewBag.Qualifications = await unifiedIntake.GetQualificationOptionsAsync(posting.TenantId);
        ViewBag.Criteria = posting.Requisition is null ? null : unifiedIntake.CriteriaFor(posting.Requisition);
        // HCM-030 (E4/E5): required document types and the attachment limits (help text).
        ViewBag.RequiredDocumentTypes = CandidateDocumentTypes.Parse(posting.Requisition?.RequiredDocumentTypes);
        ViewBag.DocumentLimits = recruitmentOptions.Value.CandidateDocuments;
    }

    /// <summary>
    /// COM-030 (F2): every new application needs a phone or an email; given values must be valid (the phone is
    /// stored in E.164 with <c>Recruitment:Portal:PhoneCountryCode</c>). Consent needs a channel (Email/Sms) whose contact
    /// is present; the channel is kept only with consent (legacy postings get no status messages, so no consent).
    /// Errors go to ModelState; the result holds the values to store.
    /// </summary>
    private (string? Phone, string? Email, NotificationChannel? Channel) ValidateContact(
        CitizenApplicationApplyViewModel vm, bool requisitionLinked)
    {
        string? phone = null;
        if (!string.IsNullOrWhiteSpace(vm.Phone))
        {
            if (CandidateContactRules.TryNormalizePhone(vm.Phone, recruitmentOptions.Value.Portal.PhoneCountryCode, out var normalized))
                phone = normalized;
            else
                ModelState.AddModelError(nameof(vm.Phone), "رقم الهاتف غير صالح.");
        }

        string? email = null;
        if (!string.IsNullOrWhiteSpace(vm.Email))
        {
            if (CandidateContactRules.IsValidEmail(vm.Email))
                email = vm.Email.Trim();
            else
                ModelState.AddModelError(nameof(vm.Email), "البريد الإلكتروني غير صالح.");
        }

        // Every new application needs a contact (legacy postings too); consent and channel are requisition-only.
        if (string.IsNullOrWhiteSpace(vm.Phone) && string.IsNullOrWhiteSpace(vm.Email))
            ModelState.AddModelError(nameof(vm.Phone), "يرجى إدخال رقم الهاتف أو البريد الإلكتروني للتواصل بشأن طلبك.");

        if (!requisitionLinked)
            return (phone, email, null);

        if (vm.PreferredChannel is not null and not (NotificationChannel.Email or NotificationChannel.Sms))
        {
            ModelState.AddModelError(nameof(vm.PreferredChannel), "قناة الإشعارات غير صالحة.");
            return (phone, email, null);
        }
        if (!vm.NotificationConsent)
            return (phone, email, null);

        switch (vm.PreferredChannel)
        {
            case null:
                ModelState.AddModelError(nameof(vm.PreferredChannel), "يرجى اختيار قناة الإشعارات.");
                return (phone, email, null);
            case NotificationChannel.Email when string.IsNullOrWhiteSpace(vm.Email):
                ModelState.AddModelError(nameof(vm.PreferredChannel), "لتلقي الإشعارات بالبريد الإلكتروني يرجى إدخال البريد الإلكتروني.");
                return (phone, email, null);
            case NotificationChannel.Sms when string.IsNullOrWhiteSpace(vm.Phone):
                ModelState.AddModelError(nameof(vm.PreferredChannel), "لتلقي الإشعارات برسالة نصية يرجى إدخال رقم الهاتف.");
                return (phone, email, null);
            default:
                return (phone, email, vm.PreferredChannel);
        }
    }

    /// <summary>
    /// The candidate's reference: one national sequence for every agency (CodeGenerationRequests.CitizenReference), so it is
    /// numbered inside the national tenant (PLAN-69: its counter is a national row), then the apply goes on in the posting's agency.
    /// </summary>
    private async Task<string> CitizenReferenceAsync()
    {
        using var national = TenantIdFlow.Enter(HRManagement.SharedKernel.Tenancy.NationalTenant.Id);
        return (await codeGenerator.GenerateAsync(CodeGenerationRequests.CitizenReference())).Code;
    }

    private IQueryable<PublicJobPosting> PublicPostings() =>
        db.PublicJobPostings
            .ForPublicCareers();

    /// <summary>
    /// The product's definition of a posting published to the public: what its page shows. A posting without a requisition while it
    /// is published (its competition's page is the other way in, see <see cref="Details"/>); a posting with one while that
    /// requisition is published and the posting is published or its intake closed (by the job or by its closing date) while
    /// selection continues. Never a posting that was not published (PLAN-69 review: a draft past its closing date was shown).
    /// careers_public_read admits exactly these rows and the postings of announced competitions; Ops069PublicCareersPolicyTests
    /// compares the two.
    /// </summary>
    public static bool ShownOnItsPage(PublicJobPosting posting, DateOnly today) =>
        posting.RequisitionId is null
            ? posting.IsPublished
            : (posting.IsPublished || posting.Requisition?.IntakeClosedAt is not null || posting.ClosingDate < today) && IsCareersVisible(posting);

    private static bool IsCareersVisible(PublicJobPosting posting)
    {
        if (posting.RequisitionId is null)
            return true;

        return posting.Requisition is { Status: RequisitionStatus.Published };
    }
}
