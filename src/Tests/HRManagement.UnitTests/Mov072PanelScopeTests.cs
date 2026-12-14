using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-72 (P-7): the approver sees, before he decides, what his decision would meet — and only as far as his scope reaches. A
/// conflict with a movement in his scope carries its kind, reference, state, period and a link; one outside it (a transfer between
/// units he cannot see, or a central-only kind for a branch-scoped user) is named by its kind and «خارج نطاقك» only — on the panel
/// and in the refusal alike. The employee's refusal reasons and a leave's notice show on the panel.
/// </summary>
public sealed class Mov072PanelScopeTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid InBranch = Guid.NewGuid();
    private static readonly Guid Elsewhere = Guid.NewGuid();

    private static MovementsDbContext Db()
    {
        var db = new MovementsDbContext(new DbContextOptionsBuilder<MovementsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.OrgUnitSnapshots.AddRange(
            new OrgUnitSnapshot { Id = Branch, MaterializedPath = $"/{Branch:D}/", Code = "BR", NameAr = "فرع" },
            new OrgUnitSnapshot { Id = InBranch, ParentId = Branch, MaterializedPath = $"/{Branch:D}/{InBranch:D}/", Code = "BR-1", NameAr = "مديرية" },
            new OrgUnitSnapshot { Id = Elsewhere, MaterializedPath = $"/{Elsewhere:D}/", Code = "HQ", NameAr = "مركز" });
        return db;
    }

    private static T As<T>(T controller, bool scoped) where T : Controller
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new(ClaimTypes.Role, HrManagementRoles.HrManagementApprover) };
        if (scoped)
        {
            // A branch manager's scope (HrOrgScopeVisibility.IsBranchScoped): his branch's units only.
            claims.Add(new Claim(ClaimTypes.Role, HrManagementRoles.BranchManager));
            claims.Add(new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, Branch.ToString("D")));
        }
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static TransferRequest Transfer(Guid employee, ApprovalStatus status, Guid from, Guid to, DateOnly effective) => new()
    {
        EmployeeId = employee,
        FromOrgUnitId = from,
        ToOrgUnitId = to,
        Status = status,
        EffectiveDate = effective,
        RequestDate = Today,
        SourceLegalRegimeId = "law50",
        RequestedBy = Guid.NewGuid(),
    };

    [Fact]
    public async Task A_conflict_in_scope_is_named_and_linked_and_one_outside_is_its_kind_and_out_of_scope_only()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var mine = Transfer(employee, ApprovalStatus.Pending, InBranch, InBranch, Today.AddDays(10));
        var visible = Transfer(employee, ApprovalStatus.Approved, InBranch, InBranch, Today.AddDays(5));
        db.TransferRequests.AddRange(mine, visible);
        await db.SaveChangesAsync();
        var hiddenRow = Transfer(employee, ApprovalStatus.Approved, InBranch, Elsewhere, Today.AddDays(5));
        db.TransferRequests.Add(hiddenRow);
        var secondment = new SecondmentRequest { EmployeeId = employee, HostOrg = "x", StartDate = Today, EndDate = Today.AddDays(40), Status = SecondmentStatus.Active };
        db.SecondmentRequests.Add(secondment);
        await db.SaveChangesAsync();

        var eligibility = new Mov072Eligibility(EmployeeMovementEligibility.Movable([EmployeeMovementEligibility.OnLeaveNotice]));
        var guard = Mov072GuardForTests.For(db, eligibility);
        var branchApprover = As(new TransferRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), guard), scoped: true);

        var panel = await MovementDecisionUi.PanelAsync(branchApprover, db, guard, OpenMovement.From(mine));

        Assert.Equal(3, panel.Conflicts.Count);
        var linked = Assert.Single(panel.Conflicts, c => c.Id == visible.Id);
        Assert.Contains(MovementConflictRules.ReferenceOf(visible.Id), linked.Text, StringComparison.Ordinal);
        Assert.Equal("TransferRequests", linked.Controller);
        foreach (var outside in panel.Conflicts.Where(c => c.Id != visible.Id))
        {
            Assert.Null(outside.Controller);
            Assert.EndsWith(MovementConflictVisibility.OutOfScope, outside.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(MovementConflictRules.ReferenceOf(hiddenRow.Id), outside.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(MovementConflictRules.ReferenceOf(secondment.Id), outside.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(Today.AddDays(40).ToString("yyyy-MM-dd"), outside.Text, StringComparison.Ordinal);
        }

        Assert.Contains(panel.Conflicts, c => c.Text.StartsWith(MovementConflictRules.ReasonOf(MovementConflictRule.TransferMeetsTemporary), StringComparison.Ordinal)
                                              && c.Text.Contains("طلب الانتداب", StringComparison.Ordinal));
        Assert.Equal([EmployeeMovementEligibility.OnLeaveNotice], panel.Notices);
        Assert.False(panel.Clear);

        // The same answer on the refusal: the approval is refused and its message redacts what is outside the scope.
        var result = await branchApprover.Approve(mine.Id, panel.Fingerprint);
        Assert.IsType<RedirectToActionResult>(result);
        var error = Assert.IsType<string>(branchApprover.TempData["Error"]);
        Assert.Contains(MovementConflictRules.ReferenceOf(visible.Id), error, StringComparison.Ordinal);
        Assert.DoesNotContain(MovementConflictRules.ReferenceOf(hiddenRow.Id), error, StringComparison.Ordinal);
        Assert.DoesNotContain(MovementConflictRules.ReferenceOf(secondment.Id), error, StringComparison.Ordinal);
        Assert.DoesNotContain(MovementDecisionUi.ChangedSincePage, error, StringComparison.Ordinal);
        Assert.Equal(ApprovalStatus.Pending, (await db.TransferRequests.AsNoTracking().SingleAsync(t => t.Id == mine.Id)).Status);
    }

    [Fact]
    public async Task An_unrestricted_approver_sees_every_conflict_with_its_link_and_the_refusal_says_when_the_answer_changed()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var mine = Transfer(employee, ApprovalStatus.Pending, InBranch, Elsewhere, Today.AddDays(10));
        db.TransferRequests.Add(mine);
        await db.SaveChangesAsync();
        var guard = Mov072GuardForTests.For(db);
        var central = As(new TransferRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), guard), scoped: false);

        var clear = await MovementDecisionUi.PanelAsync(central, db, guard, OpenMovement.From(mine));
        Assert.True(clear.Clear);

        // Another transfer is approved after the page was shown: the decision finds it and says the answer changed.
        var later = Transfer(employee, ApprovalStatus.Approved, Elsewhere, Elsewhere, Today.AddDays(3));
        db.TransferRequests.Add(later);
        var delegation = new DelegationRequest { EmployeeId = employee, HostOrg = "x", StartDate = Today, EndDate = Today.AddDays(60), Status = DelegationRequestStatus.Approved };
        db.DelegationRequests.Add(delegation);
        await db.SaveChangesAsync();

        await central.Approve(mine.Id, clear.Fingerprint);
        var error = Assert.IsType<string>(central.TempData["Error"]);
        Assert.StartsWith(MovementDecisionUi.ChangedSincePage, error, StringComparison.Ordinal);
        Assert.Contains(MovementConflictRules.ReferenceOf(later.Id), error, StringComparison.Ordinal);
        Assert.Contains(MovementConflictRules.ReferenceOf(delegation.Id), error, StringComparison.Ordinal);

        var panel = await MovementDecisionUi.PanelAsync(central, db, guard, OpenMovement.From(mine));
        Assert.All(panel.Conflicts, c => Assert.NotNull(c.Controller));
        Assert.Contains(panel.Conflicts, c => c.Controller == "DelegationRequests" && c.Id == delegation.Id);
    }

    [Fact]
    public async Task The_panel_shows_why_the_employee_may_not_be_moved()
    {
        await using var db = Db();
        var mine = Transfer(Guid.NewGuid(), ApprovalStatus.Pending, InBranch, InBranch, Today);
        db.TransferRequests.Add(mine);
        await db.SaveChangesAsync();
        var guard = Mov072GuardForTests.For(db, new Mov072Eligibility(EmployeeMovementEligibility.NotMovable([EmployeeMovementEligibility.OpenSeparation])));
        var central = As(new TransferRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), guard), scoped: false);

        var panel = await MovementDecisionUi.PanelAsync(central, db, guard, OpenMovement.From(mine));

        Assert.Equal([EmployeeMovementEligibility.OpenSeparation], panel.Reasons);
        Assert.Empty(panel.Conflicts);
        Assert.False(panel.Clear);
    }
}
