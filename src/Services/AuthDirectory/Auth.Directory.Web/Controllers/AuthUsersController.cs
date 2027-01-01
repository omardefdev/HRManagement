using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using Auth.Directory.Web.Models;
using Microsoft.Extensions.Configuration;
using HRManagement.SharedKernel.SeparationOfDuties;
using HRManagement.ServiceDefaults.Integration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace Auth.Directory.Web.Controllers;

public class AuthUsersController : Controller
{
    public const string CutOffReEnableRefusedMessage =
        "لا يمكن تفعيل حساب قُطع وصوله في Keycloak من هنا: يعود بتعويض الفصل نفسه، أو بانتهاء الحالة التي أوقفته، أو بإعادة التعيين.";

    public const string RoleBeforeProvisioningMessage =
        "لم يُزوَّد هذا الحساب بعد، فلا يصل إليه دور: زوّده أولاً من «دفعات تزويد الحسابات» أو من صفحته، ثم امنحه أدواره.";

    public const string UnknownRoleMessage = "الأدوار: بين ما أُرسل دور غير موجود. افتح الصفحة من جديد واختر الأدوار من القائمة.";

    private readonly AuthDirectoryDbContext _db;
    private readonly IKeycloakUserProvisioningService _keycloak;
    private readonly IHrCoreLookupClient? _hrCoreLookup;
    private readonly IdentityLeaverReconciler? _reconciler;
    private readonly IdentityProvisioningService? _provisioning;
    private readonly IConfiguration? _configuration;

    public AuthUsersController(
        AuthDirectoryDbContext db,
        IKeycloakUserProvisioningService keycloak,
        IHrCoreLookupClient? hrCoreLookup = null,
        IdentityLeaverReconciler? reconciler = null,
        IdentityProvisioningService? provisioning = null,
        IConfiguration? configuration = null)
    {
        _db = db;
        _keycloak = keycloak;
        _hrCoreLookup = hrCoreLookup;
        _reconciler = reconciler;
        _provisioning = provisioning;
        _configuration = configuration;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    private const int LastFailedShown = 10;

    /// <summary>PLAN-82 (P-9, P-14): searched, filtered and paged; a filter that cannot be read is said and nothing is filtered.</summary>
    public async Task<IActionResult> Index(LoginFilter filter, CancellationToken ct)
    {
        filter.NormalizePaging();
        var logins = new LoginDirectory(_db);
        var found = ModelState.IsValid ? await logins.FindAsync(filter, ct) : _db.AuthUsers.AsNoTracking();
        // PLAN-62: «فشل التزويد» — the failed provisionings, their error and the retry.
        var failed = _db.AuthUsers.AsNoTracking().Where(u => u.IdpProvisioningStatus == IdpProvisioningStatuses.Failed);
        return View(new LoginListPage(
            filter,
            await logins.PageAsync(found, filter, ct),
            await logins.UnitNameAsync(filter.UnitId, ct),
            await _db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(ct),
            await failed.OrderByDescending(u => u.UpdatedAt).ThenBy(u => u.Username).Take(LastFailedShown).ToListAsync(ct),
            await failed.CountAsync(ct),
            // PLAN-62: the leavers' logins the reconciliation could not settle.
            _reconciler is null ? [] : await _reconciler.NeedsAttentionAsync(ct)));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var user = await _db.AuthUsers
            .Include(u => u.Tokens)
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null) return NotFound();
        ViewBag.EmployeeName = await ResolveEmployeeNameAsync(user.EmployeeId);
        return View(user);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var user = await _db.AuthUsers
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null) return NotFound();

        await PopulateEditLookupsAsync();
        return View(user);
    }

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, bool isActive, Guid[] selectedRoles, string? secondApproverName)
    {
        var user = await _db.AuthUsers
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null) return NotFound();

        var assignorId = ParseUserId(User);
        if (assignorId is null)
        {
            TempData["Error"] = "تعذر تحديد هوية المانح من التوكن";
            return RedirectToAction(nameof(Edit), new { id });
        }

        var selected = (selectedRoles ?? Array.Empty<Guid>()).ToHashSet();
        // PLAN-85 (P-11): the rule reads the roles that were chosen, never the list of a page; an id that is no role is refused, not passed over.
        var roleById = await _db.Roles.AsNoTracking().Where(r => selected.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
        if (roleById.Count != selected.Count)
        {
            TempData["Error"] = UnknownRoleMessage;
            await PopulateEditLookupsAsync(secondApproverName);
            return View(user);
        }

        var currentRoleIds = user.UserRoles.Select(ur => ur.RoleId).ToHashSet();
        var toAdd = selected.Except(currentRoleIds).ToList();
        var remainingRoleNames = user.UserRoles
            .Where(ur => selected.Contains(ur.RoleId) && ur.Role is not null)
            .Select(ur => ur.Role!.Name)
            .ToList();

        var assignorRoles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        var secondApprover = await SecondApproverAsync(secondApproverName);
        var sod = new SeparationOfDutiesService();

        // PLAN-82: Keycloak hears of a role from this page alone, and there is nobody there to give it to yet.
        if (toAdd.Count > 0 && string.IsNullOrEmpty(user.KeycloakUserId) && user.IdpProvisioningStatus == IdpProvisioningStatuses.Deferred)
        {
            TempData["Error"] = RoleBeforeProvisioningMessage;
            await PopulateEditLookupsAsync(secondApproverName);
            return View(user);
        }

        foreach (var roleId in toAdd)
        {
            var role = roleById[roleId];
            SodResult guardResult;
            if (RoleAssignmentGuard.IsPrivileged(role.Name))
            {
                if (!secondApprover.HasValue)
                {
                    TempData["Error"] = string.IsNullOrWhiteSpace(secondApproverName)
                        ? $"منح الدور الحساس '{role.Name}' يتطلب موافقة معتمد ثانٍ (اعتماد مزدوج): اكتب اسم دخوله."
                        : "لا حساب بهذا الاسم للمعتمد الثاني: اكتب اسم دخوله كاملاً كما يكتبه عند الدخول.";
                    await PopulateEditLookupsAsync(secondApproverName);
                    return View(user);
                }

                var secondApproverIsValid = await _db.AuthUsers
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == secondApprover.Value
                        && u.IsActive
                        && u.Id != user.Id
                        && u.Id != assignorId.Value);
                if (!secondApproverIsValid)
                {
                    TempData["Error"] = "المعتمد الثاني صاحب حساب فعّال، غير المانح وغير صاحب هذا الحساب.";
                    await PopulateEditLookupsAsync(secondApproverName);
                    return View(user);
                }

                guardResult = RoleAssignmentGuard.ValidatePrivilegedGrant(
                    assignorId.Value,
                    secondApprover.Value,
                    user.Id,
                    remainingRoleNames,
                    role.Name,
                    sod);
            }
            else
            {
                guardResult = RoleAssignmentGuard.ValidateGrant(
                    assignorId.Value,
                    assignorRoles,
                    user.Id,
                    remainingRoleNames,
                    role.Name,
                    sod);
            }

            if (!guardResult.Allowed)
            {
                TempData["Error"] = guardResult.DenialReason;
                await PopulateEditLookupsAsync(secondApproverName);
                return View(user);
            }

            remainingRoleNames.Add(role.Name);
        }

        // PLAN-62: a login whose Keycloak cut-off is confirmed (a separation, a status that ends access, the daily reconciliation) comes back
        // only by that separation's compensation, the status's return, or PLAN-63's rehire, never here: the reconciliation would disable
        // a user enabled here again, and a leaver must not get his access back from this screen.
        if (isActive && !user.IsActive && (user.IdpDisabledBySeparationId is not null || user.IdpDisabledAt is not null))
        {
            TempData["Error"] = CutOffReEnableRefusedMessage;
            await PopulateEditLookupsAsync(secondApproverName);
            return View(user);
        }

        user.IsActive = isActive;

        var toRemove = user.UserRoles.Where(ur => !selected.Contains(ur.RoleId)).ToList();
        foreach (var ur in toRemove)
            _db.UserRoles.Remove(ur);

        foreach (var roleId in toAdd)
        {
            _db.UserRoles.Add(new UserRole
            {
                AuthUserId = user.Id,
                RoleId = roleId,
                AssignedAt = DateTime.UtcNow,
                AssignedBy = User.Identity?.Name
            });
        }

        _db.AuthAuditLogs.Add(new AuthAuditLog
        {
            Action = "EditUser",
            EntityType = nameof(AuthUser),
            EntityId = user.Id,
            PerformedBy = User.Identity?.Name,
            Details = $"IsActive={isActive}, Roles=[{string.Join(",", selected)}], SecondApprover={secondApprover}"
        });

        await _db.SaveChangesAsync();

        HRManagement.ServiceDefaults.SecurityAudit.Log(
            HttpContext,
            HRManagement.ServiceDefaults.SecurityAudit.EventTypes.RoleChange,
            resource: $"AuthUser:{user.Id}",
            detailJson: $"{{\"roles\":[{string.Join(",", selected.Select(r => $"\"{r}\""))}],\"isActive\":{(isActive ? "true" : "false")}}}");

        if (!string.IsNullOrEmpty(user.KeycloakUserId))
        {
            var kcResult = isActive
                ? await _keycloak.TryEnableUserAsync(user.KeycloakUserId)
                : await _keycloak.TryDisableUserAsync(user.KeycloakUserId);

            if (kcResult.Attempted && !kcResult.Success)
            {
                TempData["Error"] = $"تم حفظ المستخدم محلياً لكن فشلت مزامنة Keycloak: {kcResult.Detail}";
                return RedirectToAction(nameof(Details), new { id });
            }

            var roleNames = await _db.UserRoles
                .AsNoTracking()
                .Where(ur => ur.AuthUserId == user.Id)
                .Include(ur => ur.Role)
                .Select(ur => ur.Role!.Name)
                .ToArrayAsync();

            if (roleNames.Length > 0)
            {
                var rolesResult = await _keycloak.TryAssignRealmRolesAsync(user.KeycloakUserId, roleNames);
                if (rolesResult.Attempted && !rolesResult.Success)
                {
                    TempData["Error"] = $"تم حفظ المستخدم لكن فشلت مزامنة الأدوار: {rolesResult.Detail}";
                    return RedirectToAction(nameof(Details), new { id });
                }
            }
        }

        TempData["Success"] = "تم تحديث المستخدم";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-82: the second approver by the whole login name. A list of the first logins of an agency of thousands never reached him.</summary>
    private async Task<Guid?> SecondApproverAsync(string? name)
    {
        var written = name?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(written))
            return null;
        return await _db.AuthUsers.AsNoTracking().Where(u => u.Username.ToLower() == written).Select(u => (Guid?)u.Id).FirstOrDefaultAsync();
    }

    private async Task PopulateEditLookupsAsync(string? secondApproverName = null)
    {
        ViewBag.AllRoles = await _db.Roles
            .AsNoTracking()
            .OrderBy(r => r.Name)
            .ToListAsync();
        ViewBag.SecondApproverName = secondApproverName;
    }

    private async Task<string> ResolveEmployeeNameAsync(Guid? employeeId)
    {
        if (!employeeId.HasValue)
            return "غير مرتبط بموظف";

        try
        {
            if (_hrCoreLookup is null)
                return "غير متاح";

            var result = await _hrCoreLookup.GetEmployeesByIdsAsync([employeeId.Value], HttpContext.RequestAborted);
            return result.FirstOrDefault()?.Label ?? "غير متاح";
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<AuthUsersController>>()
                .LogWarning(ex, "Employee name lookup failed for auth user details.");
            return "غير متاح";
        }
    }

    /// <summary>PLAN-62 (P-6): the Keycloak user provisioned again through the service (create or link, roles, read-back).</summary>
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> SyncFromKeycloak(Guid id, CancellationToken cancellationToken) =>
        ProvisionAsync(id, "SyncFromKeycloak", cancellationToken);

    /// <summary>PLAN-62 (P-6): a failed provisioning tried again; a success moves it to Succeeded.</summary>
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RetryProvision(Guid id, CancellationToken cancellationToken) =>
        ProvisionAsync(id, "RetryProvision", cancellationToken);

    private async Task<IActionResult> ProvisionAsync(Guid id, string action, CancellationToken cancellationToken)
    {
        var user = await _db.AuthUsers.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null) return NotFound();

        if (user.EmployeeId is null)
        {
            TempData["Error"] = "لا يمكن المزامنة: المستخدم غير مرتبط بموظف";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (IdentityProvisioningService.IsInactiveOrCutOff(user))
        {
            TempData["Error"] = IdentityProvisioningService.InactiveOrCutOffMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var configuration = _configuration ?? HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!DirectorySyncSettings.Enabled(configuration))
        {
            // Never «تمت مزامنة المستخدم» while nothing reached Keycloak.
            TempData["Error"] = "المزامنة مع Keycloak معطّلة";
            return RedirectToAction(nameof(Details), new { id });
        }

        var provisioning = _provisioning ?? HttpContext.RequestServices.GetRequiredService<IdentityProvisioningService>();
        var syncRecord = new DirectorySyncRecord
        {
            SourceService = "Keycloak",
            RecordsProcessed = 1,
            StartedAt = DateTime.UtcNow
        };

        string? failure = null;
        try
        {
            await provisioning.EnsureAsync(user, null, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IdentityProvisioningService.MarkFailed(user, ex);
            failure = ex.Message;
        }

        syncRecord.SuccessCount = failure is null ? 1 : 0;
        syncRecord.FailureCount = failure is null ? 0 : 1;
        syncRecord.CompletedAt = DateTime.UtcNow;
        syncRecord.Log = failure is null ? "Provisioned and read back" : "Provisioning failed";
        _db.Set<DirectorySyncRecord>().Add(syncRecord);

        _db.AuthAuditLogs.Add(new AuthAuditLog
        {
            Action = action,
            EntityType = nameof(AuthUser),
            EntityId = user.Id,
            PerformedBy = User.Identity?.Name,
            Details = failure is null ? $"IdpProvisioningStatus={user.IdpProvisioningStatus}" : failure
        });

        await _db.SaveChangesAsync(cancellationToken);
        if (failure is null)
            TempData["Success"] = "تم تزويد المستخدم في Keycloak والتحقق منه";
        else
            TempData["Error"] = failure;
        return RedirectToAction(nameof(Details), new { id });
    }
}
