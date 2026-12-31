using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Web.ViewModels;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;
using HRManagement.ServiceDefaults.Integration;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.LeaveBalance), OutOfScope = OrgScopeAnswer.Forbid)]
public class LeaveBalancesController : Controller
{
    private readonly IContractsRepository _repo;
    private readonly ContractsDbContext _db;
    private readonly IHrCoreLookupClient _hrCoreLookup;
    private readonly LeaveEntitlementService _entitlement;
    private readonly Microsoft.Extensions.Options.IOptions<LeaveYearOpeningOptions> _opening;
    private readonly TimeProvider _clock;
    private readonly LeaveAdjustmentService _adjustments;
    private readonly Microsoft.Extensions.Options.IOptions<LeaveAdjustmentOptions> _adjustmentOptions;
    private readonly LeaveOpeningBalanceImport _openingImport;
    private readonly Microsoft.Extensions.Options.IOptions<LeaveOpeningImportOptions> _openingOptions;

    public LeaveBalancesController(
        IContractsRepository repo,
        ContractsDbContext db,
        IHrCoreLookupClient hrCoreLookup,
        LeaveEntitlementService entitlement,
        Microsoft.Extensions.Options.IOptions<LeaveYearOpeningOptions> opening,
        TimeProvider clock,
        LeaveAdjustmentService adjustments,
        Microsoft.Extensions.Options.IOptions<LeaveAdjustmentOptions> adjustmentOptions,
        LeaveOpeningBalanceImport openingImport,
        Microsoft.Extensions.Options.IOptions<LeaveOpeningImportOptions> openingOptions)
    {
        _adjustments = adjustments;
        _adjustmentOptions = adjustmentOptions;
        _openingImport = openingImport;
        _openingOptions = openingOptions;
        _repo = repo;
        _db = db;
        _hrCoreLookup = hrCoreLookup;
        _entitlement = entitlement;
        _opening = opening;
        _clock = clock;
    }

    /// <summary>The list's page size.</summary>
    public const int PageSize = 50;

    /// <summary>
    /// PLAN-71 (§6, P-9): the balances of a year — filters, the caller's scope (always) and the page in one query, with the total. A balance
    /// of a type that no longer uses one (P-8) is shown as not in use.
    /// </summary>
    public async Task<IActionResult> Index(Guid? employeeId, int? year, LeaveType? leaveType, int page = 1)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;

        if (employeeId is { } eid)
        {
            if (await this.ForbidIfEmployeeOutOfScopeAsync(
                    User, eid, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots) is { } empDenied)
                return empDenied;
        }

        var currentYear = year ?? LeaveYearClock.Today(_clock).Year;
        var query = _repo.LeaveBalances.AsNoTracking().Where(b => b.Year == currentYear);
        if (employeeId.HasValue)
            query = query.Where(b => b.EmployeeId == employeeId.Value);
        if (leaveType.HasValue)
            query = query.Where(b => b.LeaveType == leaveType.Value);
        if (scope.MustFilter)
        {
            var allowedEmployees = _db.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value))
                .Select(e => e.EmployeeId);
            query = query.Where(b => allowedEmployees.Contains(b.EmployeeId));
        }

        var total = await query.CountAsync();
        var pages = Math.Max(1, (total + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 1, pages);
        var balances = await query.OrderBy(b => b.EmployeeId).ThenBy(b => b.LeaveType).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();
        var policies = await _repo.LeavePolicies.AsNoTracking().ToListAsync();
        ViewBag.NotInUse = Enum.GetValues<LeaveType>()
            .Where(t => !HR.Contracts.Domain.Services.LeaveAndAdvanceRules.UsesBalance(policies.FirstOrDefault(p => p.LeaveType == t), t))
            .ToHashSet();
        ViewBag.Year = currentYear;
        ViewBag.EmployeeId = employeeId;
        ViewBag.LeaveTypeFilter = leaveType;
        ViewBag.Total = total;
        ViewBag.Page = page;
        ViewBag.Pages = pages;
        var nameIds = balances.Select(b => b.EmployeeId).ToList();
        if (employeeId.HasValue)
            nameIds.Add(employeeId.Value);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(nameIds);
        return View(balances);
    }

    /// <summary>
    /// PLAN-71 (§1): one balance and its ledger — every line that moved it, with its kind, side, days, source and actor — and whether
    /// the balance equals its lines.
    /// </summary>
    public async Task<IActionResult> Details(Guid id)
    {
        var balance = await _repo.LeaveBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        if (balance is null) return NotFound();
        if (await this.ForbidIfEmployeeOutOfScopeAsync(User, balance.EmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots) is { } denied)
            return denied;

        var lines = await _repo.LeaveBalanceEntries.AsNoTracking()
            .Where(e => e.LeaveBalanceId == id)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Kind)
            .ToListAsync();
        ViewBag.Lines = lines;
        ViewBag.Adjustments = await _repo.LeaveBalanceAdjustments.AsNoTracking()
            .Where(a => a.LeaveBalanceId == id).OrderByDescending(a => a.CreatedAt).ToListAsync();
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync([balance.EmployeeId]);
        return View(balance);
    }

    /// <summary>
    /// PLAN-71 (§1, P-4): the balances of the caller's agency (and scope) whose numbers differ from their ledger lines — what the daily
    /// reconciliation counts. It corrects nothing: an adjustment by two people, or a repair, explains a difference.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    public async Task<IActionResult> Differences(int page = 1)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;

        var query = LeaveBalanceReconciliation.Differences(_repo, scope.MustFilter
            ? _db.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value))
                .Select(e => e.EmployeeId)
            : null);

        page = Math.Max(1, page);
        var total = await query.CountAsync();
        var rows = await query.Skip((page - 1) * SearchFilterBase.MaxPageSize).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.Total = total;
        ViewBag.Page = page;
        ViewBag.PageSize = SearchFilterBase.MaxPageSize;
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(rows.Select(r => r.EmployeeId));
        return View(rows);
    }

    private async Task<Dictionary<Guid, string>> ResolveEmployeeNamesAsync(IEnumerable<Guid> ids)
    {
        var result = ids.Distinct().ToDictionary(id => id, _ => "غير متاح");
        try
        {
            foreach (var row in await _hrCoreLookup.GetEmployeesByIdsAsync(result.Keys.ToList()))
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<LeaveBalancesController>>()
                .LogWarning(ex, "Employee name lookup failed for leave balances.");
        }
        return result;
    }

    public IActionResult Create()
    {
        return View(new LeaveBalanceCreateViewModel { Year = LeaveYearClock.Today(_clock).Year });
    }

    /// <summary>
    /// PLAN-71 (P-5, P-7): one employee's balance of one type and year, made as the hire and the year's opening make it — the policy's
    /// entitlement in proportion to the service start, through the ledger. No number is typed: a type without a balance, a balance that
    /// exists, a year that is not open (the current, and the next inside the window: a past year comes by the opening file), an employee
    /// outside the caller's scope, or one with no hire date is refused.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveBalanceCreateViewModel vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(vm);
        if (await this.ForbidIfEmployeeOutOfScopeAsync(User, vm.EmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots, ct) is { } denied)
            return denied;

        var today = LeaveYearClock.Today(_clock);
        var open = LeaveYearClock.OpenYears(today, _opening.Value.DaysAhead);
        // A past year is not made here: its used days are not the system's to know, and its remainder would reach a leaver's settlement
        // on one person's action. It comes by the opening file (a dry run by one person, the apply by another).
        if (!open.Contains(vm.Year))
        {
            ModelState.AddModelError("", "يُنشأ الرصيد للسنة الحالية، أو للسنة التالية خلال نافذة فتحها؛ ورصيد سنة سابقة يُنقل بملف الأرصدة الافتتاحية.");
            return View(vm);
        }

        var policy = await _repo.LeavePolicies.AsNoTracking().FirstOrDefaultAsync(p => p.LeaveType == vm.LeaveType, ct);
        if (policy is null || !policy.UsesBalance)
        {
            ModelState.AddModelError("", "هذا النوع من الإجازة لا يُحتسب من رصيد سنوي؛ تُقاس طلباته بحدود سياسته.");
            return View(vm);
        }

        if (await _repo.LeaveBalances.AnyAsync(b => b.EmployeeId == vm.EmployeeId && b.LeaveType == vm.LeaveType && b.Year == vm.Year, ct))
        {
            ModelState.AddModelError("", "يوجد رصيد مسجل لهذا الموظف/النوع/السنة بالفعل.");
            return View(vm);
        }

        LeaveEntitlementOutcome outcome;
        try
        {
            outcome = await _entitlement.EnsureAsync(vm.EmployeeId, vm.Year, null,
                new LeaveBalanceMovement(LeaveBalanceEntrySource.SingleCreate, Guid.NewGuid().ToString("D"), ParseUserId(User)), ct, vm.LeaveType);
        }
        catch (LeaveYearOpeningUnavailableException)
        {
            ModelState.AddModelError("", "تعذّر قراءة تاريخ تعيين الموظف من الموارد البشرية الأساسية؛ لم يُنشأ شيء.");
            return View(vm);
        }

        if (outcome.Refusal is not null || outcome.Made == 0)
        {
            ModelState.AddModelError("", outcome.Refusal is { } refusal ? refusal : "لم يكن الموظف في الخدمة في تلك السنة؛ لم يُنشأ رصيد.");
            return View(vm);
        }

        await _repo.SaveChangesAsync(ct);
        TempData["Success"] = "تم إنشاء الرصيد بقيمة سياسة الإجازة";
        return RedirectToAction(nameof(Index), new { year = vm.Year });
    }

    /// <summary>
    /// PLAN-71 (§2, P-5): the year's opening for the caller's agency — a dry run (how many balances each type would make, and for whom none
    /// can be made), the recent runs' record, then the apply. The same service as the daily job, for a year the job could open.
    /// </summary>
    public async Task<IActionResult> InitializeYear(int? year, CancellationToken ct)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots, ct: ct);
        if (scope.IsDenied || scope.MustFilter)
            return Forbid();

        var open = LeaveYearClock.OpenYears(LeaveYearClock.Today(_clock), _opening.Value.DaysAhead);
        var target = year ?? open.Max();
        ViewBag.Year = target;
        ViewBag.OpenYears = open;
        ViewBag.Runs = await _repo.LeaveYearRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(20).ToListAsync(ct);
        if (!open.Contains(target))
        {
            ViewBag.Error = "لا تُفتح إلا السنة الحالية، أو السنة التالية خلال نافذة فتحها.";
            return View();
        }

        try
        {
            var plan = await _entitlement.OpenYearAsync(target, apply: false, actorId: null, ct);
            ViewBag.Plan = plan;
            ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(plan.Refusals.Select(r => r.EmployeeId));
        }
        catch (LeaveYearOpeningUnavailableException)
        {
            ViewBag.Error = "تعذّر قراءة موظفي الجهة من الموارد البشرية الأساسية؛ لا يمكن حساب الفتح الآن.";
        }

        return View();
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InitializeYear(int year, CancellationToken ct)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots, ct: ct);
        if (scope.IsDenied || scope.MustFilter)
            return Forbid();

        var open = LeaveYearClock.OpenYears(LeaveYearClock.Today(_clock), _opening.Value.DaysAhead);
        if (!open.Contains(year))
        {
            TempData["Error"] = "لا تُفتح إلا السنة الحالية، أو السنة التالية خلال نافذة فتحها.";
            return RedirectToAction(nameof(InitializeYear));
        }

        try
        {
            var result = await _entitlement.OpenYearAsync(year, apply: true, actorId: ParseUserId(User), ct);
            TempData["Success"] = result.Made == 0
                ? $"لم يُنشأ أي رصيد للسنة {year}: لكل موظف في الخدمة رصيده (تُرك {result.Skipped}، ورُفض {result.Refusals.Count})."
                : $"أُنشئ {result.Made} رصيداً للسنة {year} (تُرك {result.Skipped}، ورُفض {result.Refusals.Count}).";
        }
        catch (LeaveYearOpeningUnavailableException)
        {
            TempData["Error"] = "تعذّر قراءة موظفي الجهة من الموارد البشرية الأساسية؛ لم يُنشأ شيء، وسُجّل التشغيل فاشلاً.";
        }

        return RedirectToAction(nameof(InitializeYear), new { year });
    }

    // ---- PLAN-71 (§3, P-7): adjustments by two people ----

    public async Task<IActionResult> Adjust(Guid id, CancellationToken ct)
    {
        var balance = await _repo.LeaveBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (balance is null) return NotFound();
        if (await this.ForbidIfEmployeeOutOfScopeAsync(User, balance.EmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots, ct) is { } denied)
            return denied;
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync([balance.EmployeeId]);
        ViewBag.MaxDays = _adjustmentOptions.Value.MaxDays;
        return View(balance);
    }

    /// <summary>Records an adjustment (Pending), with a reason; another person decides it.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Adjust(Guid id, int days, string? reason, CancellationToken ct)
    {
        var balance = await _repo.LeaveBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (balance is null) return NotFound();
        if (await this.ForbidIfEmployeeOutOfScopeAsync(User, balance.EmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots, ct) is { } denied)
            return denied;
        if (ParseUserId(User) is not Guid maker)
            return Forbid();
        var (_, error) = await _adjustments.RecordAsync(id, days, reason, maker, ct);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Adjust), new { id });
        }

        TempData["Success"] = "سُجّل التعديل وهو بانتظار اعتماد موظف آخر";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>The adjustments that wait, in the caller's scope, without the caller's own (he cannot decide them), oldest first.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Adjustments(CancellationToken ct)
    {
        var me = ParseUserId(User);
        var query = (await _repo.LeaveBalanceAdjustments.AsNoTracking()
                .Where(a => a.State == LeaveAdjustmentState.Pending && a.MakerId != me)
                .InOrgScopeAsync(HttpContext, _db))
            .OrderBy(a => a.CreatedAt);
        var rows = await query.Take(SearchFilterBase.MaxPageSize).ToListAsync(ct);
        ViewBag.Total = await query.CountAsync(ct);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(rows.Select(r => r.EmployeeId));
        return View(rows);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeId(typeof(LeaveBalanceAdjustment))]
    public async Task<IActionResult> ApproveAdjustment(Guid id, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid approver)
            return Forbid();
        var (ok, error) = await _adjustments.ApproveAsync(id, approver, ct);
        if (!ok && error is null) return NotFound();
        TempData[ok ? "Success" : "Error"] = ok ? "اعتُمد التعديل وأُضيف إلى سجل الرصيد" : error;
        return RedirectToAction(nameof(Adjustments));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeId(typeof(LeaveBalanceAdjustment))]
    public async Task<IActionResult> RejectAdjustment(Guid id, string? note, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid decider)
            return Forbid();
        var (ok, error) = await _adjustments.RejectAsync(id, decider, note, ct);
        if (!ok && error is null) return NotFound();
        TempData[ok ? "Success" : "Error"] = ok ? "رُفض التعديل" : error;
        return RedirectToAction(nameof(Adjustments));
    }

    // ---- PLAN-71 (§4, P-7): the opening file, by two people ----

    /// <summary>The agency's opening files (their dry runs and applies) and the upload form.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    public async Task<IActionResult> Opening(CancellationToken ct)
    {
        var imports = await _repo.LeaveOpeningImports.AsNoTracking().OrderByDescending(i => i.UploadedAt).Take(50).ToListAsync(ct);
        ViewBag.Me = ParseUserId(User);
        ViewBag.MaxBytes = _openingOptions.Value.MaxBytes;
        return View(imports);
    }

    /// <summary>PLAN-82 (P-8): the Excel template of the opening file.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    public async Task<IActionResult> OpeningTemplate(CancellationToken ct) =>
        File(await _openingImport.BuildTemplateAsync(ct), ExcelTemplateBuilder.ContentType, "قالب الأرصدة الافتتاحية.xlsx");

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> OpeningDryRun(IFormFile? file, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid uploader)
            return Forbid();
        var (bytes, error) = await ReadUploadAsync(file, ct);
        if (bytes is null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Opening));
        }

        var result = await _openingImport.DryRunAsync(file!.FileName, bytes, uploader, await InScopeAsync(ct), ct);
        TempData[result.Clean ? "Success" : "Error"] = result.Refusal
            ?? (result.Clean
                ? $"التشغيل التجريبي سليم ({result.Rows} سطراً للسنة {result.Year}): يطبّقه موظف آخر بالملف نفسه."
                : $"في الملف {result.Errors.Count} خطأً؛ صحّحه وأعد التشغيل التجريبي.");
        return RedirectToAction(nameof(Opening));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> OpeningApply(Guid importId, IFormFile? file, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid applier)
            return Forbid();
        var (bytes, error) = await ReadUploadAsync(file, ct);
        if (bytes is null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Opening));
        }

        var result = await _openingImport.ApplyAsync(importId, bytes, applier, await InScopeAsync(ct), ct);
        TempData[result.Clean ? "Success" : "Error"] = result.Refusal
            ?? (result.Clean
                ? $"طُبّق الملف: أُنشئ {result.Made} رصيداً وعُدّل {result.Adjusted}."
                : string.Join(" ", result.Errors.Take(5)));
        return RedirectToAction(nameof(Opening));
    }

    /// <summary>An uploaded file read as bytes within the limit (never as a path).</summary>
    private async Task<(byte[]? Bytes, string? Error)> ReadUploadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return (null, LeaveOpeningBalanceImport.NoFile);
        if (file.Length > _openingOptions.Value.MaxBytes)
            return (null, LeaveOpeningBalanceImport.TooLarge);
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        return (buffer.ToArray(), null);
    }

    /// <summary>Whether an employee is in the caller's org scope (always, for an unrestricted caller).</summary>
    private async Task<Func<Guid, bool>> InScopeAsync(CancellationToken ct)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots, ct: ct);
        if (scope.IsDenied)
            return _ => false;
        if (!scope.MustFilter)
            return _ => true;
        var allowed = (await _db.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value))
                .Select(e => e.EmployeeId).ToListAsync(ct))
            .ToHashSet();
        return allowed.Contains;
    }

    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }
}
