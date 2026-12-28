using System.Security.Claims;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.HireCases;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.ViewModels;
using HRManagement.SharedKernel.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HR.Contracts.Infrastructure.Data;

namespace HR.Contracts.Web.Controllers;

[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.ServiceTransaction), OutOfScope = OrgScopeAnswer.Forbid)]
public class ServiceTransactionsController : Controller
{
    private readonly IContractsRepository _repo;
    private readonly IHrCoreLookupClient _hrCoreLookup;
    private readonly ContractsDbContext _db;
    public ServiceTransactionsController(IContractsRepository repo, IHrCoreLookupClient hrCoreLookup, ContractsDbContext db)
    {
        _repo = repo;
        _hrCoreLookup = hrCoreLookup;
        _db = db;
    }

    private Guid? ParseUserId()
    {
        var v = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    public async Task<IActionResult> Index(ServiceTransactionState? state, ServiceTransactionType? type, Guid? employeeId)
    {
        // QA-034 (IAM-002): branch scope. A restricted user gets 403 for an employee outside the scope and lists only
        // employees inside it (no snapshot = outside, fail-closed); an unrestricted user is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(
                User, scopedEmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots) is { } employeeDenied)
            return employeeDenied;

        var query = _repo.ServiceTransactions.AsNoTracking();
        if (scope.MustFilter)
        {
            var inScope = _db.EmployeeOrgUnitSnapshots.EmployeeIdsInScope(scope);
            query = query.Where(t => inScope.Contains(t.EmployeeId));
        }
        if (state.HasValue) query = query.Where(t => t.State == state.Value);
        if (type.HasValue) query = query.Where(t => t.TransactionType == type.Value);
        if (employeeId.HasValue) query = query.Where(t => t.EmployeeId == employeeId.Value);

        var items = await query.OrderByDescending(t => t.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.StateFilter = state;
        ViewBag.TypeFilter = type;
        ViewBag.EmployeeId = employeeId;
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(items.Select(x => x.EmployeeId).Append(employeeId ?? Guid.Empty).Where(id => id != Guid.Empty));
        return View(items);
    }

    /// <summary>PLAN-81 (P-9): the completed transactions the archive has not confirmed, in the caller's scope; late ones first of all.</summary>
    public async Task<IActionResult> AwaitingArchive(
        [FromServices] ArchiveWaitingTransactions waiting,
        [FromServices] IAuthorizationService authorization,
        [FromServices] TimeProvider clock,
        ArchiveWaitingView view = ArchiveWaitingView.Late,
        int page = 1)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;

        IQueryable<ServiceTransaction> InScope(IQueryable<ServiceTransaction> query)
        {
            if (!scope.MustFilter)
                return query;
            var employees = _db.EmployeeOrgUnitSnapshots.EmployeeIdsInScope(scope);
            return query.Where(t => employees.Contains(t.EmployeeId));
        }

        var transactions = InScope(waiting.Query(view));
        var ordered = view == ArchiveWaitingView.Old
            ? transactions.OrderByDescending(t => t.CompletedAt).ThenBy(t => t.Id)
            : transactions.OrderBy(t => t.CompletedAt).ThenBy(t => t.Id);
        var rows = await waiting.Rows(ordered).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, HttpContext.RequestAborted);

        ViewBag.CurrentView = view;
        ViewBag.WithoutSource = await InScope(waiting.WithoutSource()).CountAsync(HttpContext.RequestAborted);
        ViewBag.CanResend = (await authorization.AuthorizeAsync(User, HrManagementPolicies.HrContractsWrite)).Succeeded;
        ViewBag.Now = clock.GetUtcNow().UtcDateTime;
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(rows.Items.Select(r => r.EmployeeId));
        return View(rows);
    }

    /// <summary>PLAN-81 (P-9): asks the archive again; its answer, and nothing here, archives the transaction.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    public async Task<IActionResult> ResendToArchive([FromServices] ArchiveWaitingTransactions waiting, Guid id, ArchiveWaitingView view = ArchiveWaitingView.Late)
    {
        var refused = await waiting.ResendAsync(id, ParseUserId(), HttpContext.RequestAborted);
        TempData[refused is null ? "Success" : "Error"] = refused ?? "أُرسلت المعاملة إلى الأرشيف من جديد. يظهر مرجعها هنا حين يجيب.";
        return RedirectToAction(nameof(AwaitingArchive), new { view });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var txn = await _repo.GetServiceTransactionAsync(id, default);
        if (txn is null) return NotFound();
        ViewBag.EmployeeName = (await ResolveEmployeeNamesAsync([txn.EmployeeId]))
            .GetValueOrDefault(txn.EmployeeId, "غير متاح");
        ViewBag.ActorNames = await ResolveActorNamesAsync(txn.StateHistory.Select(h => h.ChangedBy));
        return View(txn);
    }

    public const string SeparationTransactionOwnedMessage = "الحالة يملكها سجل الفصل";

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Advance(Guid id, ServiceTransactionState nextState, string? reason)
    {
        var txn = await _repo.GetServiceTransactionAsync(id, default);
        if (txn is null) return NotFound();

        // PLAN-60 (G-SEP-11): a separation's transaction follows its record's status; it is never moved by hand.
        if (txn.TransactionType == ServiceTransactionType.Separation)
        {
            TempData["Error"] = SeparationTransactionOwnedMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-81 (P-8): a hire, a leave and an advance are archived by the archive's answer, never by hand.
        if (nextState == ServiceTransactionState.Archived && ServiceTransaction.IsArchivedByAnswer(txn.TransactionType))
        {
            TempData["Error"] = ServiceTransaction.ArchivedByAnswerMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            if (txn.TransactionType == ServiceTransactionType.Appointment
                && nextState == ServiceTransactionState.PendingApproval)
            {
                var hasContract = await _repo.Contracts.AnyAsync(c => c.EmployeeId == txn.EmployeeId, default);
                var hasCommencement = await _repo.CommencementRecords.AnyAsync(c => c.EmployeeId == txn.EmployeeId, default);
                if (!HireWorkflowRules.CanAdvanceToPendingApproval(txn, hasContract, hasCommencement))
                {
                    TempData["Error"] = "يتطلب التعيين عقداً مسجلاً وإثبات مباشرة قبل الاعتماد.";
                    return RedirectToAction(nameof(Details), new { id });
                }
            }

            txn.MoveTo(nextState, ParseUserId(), reason);
            await _repo.SaveChangesAsync(default);
            TempData["Success"] = $"تم نقل المعاملة إلى حالة {EnumDisplayExtensions.GetDisplayName(nextState)}";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<Dictionary<Guid, string>> ResolveEmployeeNamesAsync(IEnumerable<Guid> ids)
    {
        var result = ids.Distinct().ToDictionary(id => id, _ => "غير متاح");
        if (result.Count == 0)
            return result;

        try
        {
            var rows = await _hrCoreLookup.GetEmployeesByIdsAsync(result.Keys.ToList());
            foreach (var row in rows)
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<ServiceTransactionsController>>()
                .LogWarning(ex, "Employee name lookup failed for service transactions.");
        }

        return result;
    }

    private async Task<IReadOnlyDictionary<Guid, string>> ResolveActorNamesAsync(IEnumerable<Guid?> actorIds)
    {
        var ids = actorIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        var result = ids.ToDictionary(id => id, _ => "مستخدم النظام");
        try
        {
            foreach (var row in await _hrCoreLookup.GetEmployeesByIdsAsync(ids))
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<ServiceTransactionsController>>()
                .LogWarning(ex, "Actor name lookup failed for service transaction history.");
        }

        var currentUserId = ParseUserId();
        if (currentUserId.HasValue && result.ContainsKey(currentUserId.Value))
        {
            var username = User.FindFirstValue("preferred_username") ?? User.Identity?.Name;
            if (!string.IsNullOrWhiteSpace(username))
                result[currentUserId.Value] = username;
        }

        return result;
    }
}
