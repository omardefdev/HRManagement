using System.Reflection;
using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.OrgScope;
using HR.Core.Web.Controllers;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-84 (P-6, P-12): <c>GET api/lookup/org-units?under=…</c> answers the unit and the units below it, by the stored path, with the caller's
/// scope still applied; <c>under</c> is a scope key, so a branch user naming the other branch is refused by HR.Core's own org-scope filter
/// (run here in front of the real action, as the service runs it).
/// </summary>
public sealed partial class Ux084LookupTests
{
    // A tree of three levels in two branches: Root / {A / {A1 / A1a, A2}, B / B1}.
    private static readonly Guid Root = Guid.Parse("84000000-0000-4000-8000-000000000001");
    private static readonly Guid A = Guid.Parse("84000000-0000-4000-8000-0000000000a0");
    private static readonly Guid A1 = Guid.Parse("84000000-0000-4000-8000-0000000000a1");
    private static readonly Guid A1a = Guid.Parse("84000000-0000-4000-8000-0000000000aa");
    private static readonly Guid A2 = Guid.Parse("84000000-0000-4000-8000-0000000000a2");
    private static readonly Guid B = Guid.Parse("84000000-0000-4000-8000-0000000000b0");
    private static readonly Guid B1 = Guid.Parse("84000000-0000-4000-8000-0000000000b1");

    private async Task TreeAsync()
    {
        void Unit(Guid id, Guid? parent, string path, string code) =>
            _db.OrgUnits.Add(new OrgUnit { Id = id, ParentId = parent, MaterializedPath = path, Code = code, NameAr = "وحدة " + code });
        var r = $"/{Root:D}/";
        Unit(Root, null, r, "U84-R");
        Unit(A, Root, $"{r}{A:D}/", "U84-A");
        Unit(A1, A, $"{r}{A:D}/{A1:D}/", "U84-A1");
        Unit(A1a, A1, $"{r}{A:D}/{A1:D}/{A1a:D}/", "U84-A1a");
        Unit(A2, A, $"{r}{A:D}/{A2:D}/", "U84-A2");
        Unit(B, Root, $"{r}{B:D}/", "U84-B");
        Unit(B1, B, $"{r}{B:D}/{B1:D}/", "U84-B1");
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private static ClaimsPrincipal Central() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, HrManagementRoles.HrCore)], "test"));

    private static ClaimsPrincipal BranchOf(Guid unit) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, HrManagementRoles.BranchManager),
            new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, unit.ToString("D")),
        ], "test"));

    /// <summary>The org-scope filter as HR.Core registers it, then (if it lets the call through) the real action.</summary>
    private async Task<IActionResult?> OrgUnitsAsync(ClaimsPrincipal user, Guid? under, string? q = null)
    {
        var orgScope = new OrgScopeService(_db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions())));
        var services = new ServiceCollection().AddSingleton<IOrgScopeProvider>(new HrCoreOrgScopeProvider(orgScope)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services, User = user };
        var method = typeof(LookupApiController).GetMethod(nameof(LookupApiController.SearchOrgUnits))!;
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = typeof(LookupApiController).GetTypeInfo(),
            MethodInfo = method,
            ControllerName = "LookupApi",
            ActionName = method.Name,
        };
        var arguments = new Dictionary<string, object?> { ["q"] = q, ["page"] = 1, ["pageSize"] = 100, ["under"] = under };
        var context = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), descriptor), new List<IFilterMetadata>(), arguments, controller: new object());

        IActionResult? result = null;
        await new OrgScopeActionFilter<HR.Core.Infrastructure.Data.HRCoreDbContext>(_db, HrCoreOrgScopeKeys.Registry)
            .OnActionExecutionAsync(context, async () =>
            {
                var controller = Controller(user);
                controller.ControllerContext.HttpContext.RequestServices = services;
                var answer = await controller.SearchOrgUnits(q, 1, 100, under, ct: CancellationToken.None);
                result = answer.Result;
                return new ActionExecutedContext(context, new List<IFilterMetadata>(), controller);
            });
        return context.Result ?? result;
    }

    private static HashSet<Guid> Ids(IActionResult? result) =>
        Assert.IsType<LookupApiController.LookupPageDto>(Assert.IsType<OkObjectResult>(result).Value).Items.Select(i => i.Id).ToHashSet();

    [Fact]
    public async Task Under_a_branch_answers_that_branch_and_the_units_below_it_only()
    {
        await TreeAsync();

        Assert.Equal(new HashSet<Guid> { A, A1, A1a, A2 }, Ids(await OrgUnitsAsync(Central(), A)));
        Assert.Equal(new HashSet<Guid> { B, B1 }, Ids(await OrgUnitsAsync(Central(), B)));
    }

    [Fact]
    public async Task Under_a_leaf_answers_the_leaf_itself()
    {
        await TreeAsync();

        Assert.Equal(new HashSet<Guid> { A1a }, Ids(await OrgUnitsAsync(Central(), A1a)));
    }

    [Fact]
    public async Task Without_under_the_answer_is_as_before_and_an_id_that_names_no_unit_yields_none()
    {
        await TreeAsync();

        Assert.Equal(new HashSet<Guid> { Root, A, A1, A1a, A2, B, B1 }, Ids(await OrgUnitsAsync(Central(), null)));
        Assert.Empty(Ids(await OrgUnitsAsync(Central(), Guid.NewGuid())));
    }

    [Fact]
    public async Task A_branch_user_naming_the_other_branch_is_refused_and_his_own_branch_is_answered_within_his_scope()
    {
        await TreeAsync();

        Assert.IsType<ForbidResult>(await OrgUnitsAsync(BranchOf(A), B));
        Assert.IsType<ForbidResult>(await OrgUnitsAsync(BranchOf(A), B1));
        // Inside his scope: his branch's subtree; and naming his own sub-unit narrows it further.
        Assert.Equal(new HashSet<Guid> { A, A1, A1a, A2 }, Ids(await OrgUnitsAsync(BranchOf(A), A)));
        Assert.Equal(new HashSet<Guid> { A1, A1a }, Ids(await OrgUnitsAsync(BranchOf(A), A1)));
        // Without the parameter the scope applies as before.
        Assert.Equal(new HashSet<Guid> { A, A1, A1a, A2 }, Ids(await OrgUnitsAsync(BranchOf(A), null)));
    }
}
