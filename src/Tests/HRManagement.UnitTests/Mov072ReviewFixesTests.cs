using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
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
/// PLAN-72 (P5, the independent review): a refusal names every reason (the employee's status and each conflict, P-7); a period to
/// the last representable day has no end (it never breaks a decision); recording a promotion is an opening decision (D-72-1: a pending
/// promotion is open) and meets an open transfer between two regimes; an edit of a pending request re-checks it under the lock, so a
/// request approved meanwhile is never edited.
/// </summary>
public sealed class Mov072ReviewFixesTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static MovementsDbContext Db() =>
        new(new DbContextOptionsBuilder<MovementsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static T As<T>(T controller, string role) where T : Controller
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, role)], "test"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static TransferRequest Transfer(Guid employee, ApprovalStatus status, DateOnly effective, string? target = null) => new()
    {
        EmployeeId = employee,
        FromOrgUnitId = Guid.NewGuid(),
        ToOrgUnitId = Guid.NewGuid(),
        Status = status,
        EffectiveDate = effective,
        RequestDate = Today,
        SourceLegalRegimeId = "law50",
        TargetLegalRegimeId = target,
        TransitionDecisionRef = target is null ? null : "DEC-1",
        RequestedBy = Guid.NewGuid(),
    };

    [Fact]
    public async Task A_refusal_names_the_employees_status_and_every_conflict_together()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var open = Transfer(employee, ApprovalStatus.Approved, Today.AddDays(3));
        var mine = Transfer(employee, ApprovalStatus.Pending, Today.AddDays(5));
        db.TransferRequests.AddRange(open, mine);
        await db.SaveChangesAsync();
        var guard = Mov072GuardForTests.For(db, new Mov072Eligibility(EmployeeMovementEligibility.NotMovable([EmployeeMovementEligibility.Suspended])));

        var outcome = await guard.ExecuteAtomicAsync(
            new MovementDecision(MovementKind.Transfer, mine.Id, mine.TenantId, employee, MovementDecisionMode.Opening),
            _ => Task.FromResult(MovementPreparation.Proceed(OpenMovement.From(mine))),
            _ => Task.FromResult<string?>(null));

        Assert.False(outcome.Applied);
        Assert.Equal(2, outcome.Reasons.Count);
        Assert.Equal(EmployeeMovementEligibility.Suspended, outcome.Reasons[0]);
        Assert.Contains(MovementConflictRules.ReferenceOf(open.Id), outcome.Reasons[1], StringComparison.Ordinal);
        Assert.Single(outcome.Conflicts);
    }

    [Fact]
    public void A_period_to_the_last_representable_day_has_no_end_and_conflicts_like_any_other()
    {
        var employee = Guid.NewGuid();
        var forever = OpenMovement.From(new SecondmentRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee,
            HostOrg = "x",
            StartDate = Today,
            EndDate = DateOnly.MaxValue,
            Status = SecondmentStatus.Active
        });

        Assert.Null(forever.PeriodEnd);
        Assert.True(MovementConflictRules.IsOpen(forever, Today.AddYears(50)));
        var transfer = OpenMovement.From(Transfer(employee, ApprovalStatus.Approved, Today.AddYears(5)));
        Assert.Equal(MovementConflictRule.TransferMeetsTemporary, Assert.Single(MovementConflictRules.FindConflicts(transfer, [forever], Today)).Rule);
    }

    [Fact]
    public async Task Recording_a_promotion_meets_an_open_transfer_between_two_regimes_and_records_nothing()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var cross = Transfer(employee, ApprovalStatus.Approved, Today.AddDays(10), target: "law53");
        db.TransferRequests.Add(cross);
        await db.SaveChangesAsync();
        var controller = As(new PromotionRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), Mov074Payroll.For(employee).Source(), Mov074Eligibility.Evaluator(Mov074Payroll.For(employee)), Mov074Payroll.For(employee)), HrManagementRoles.HrMovements);

        var result = await controller.Create(new HR.Movements.Web.Models.PromotionRequestForm
        {
            EmployeeId = employee,
            ToGradeCode = "G4",
            ToStep = 1,
            TransitionDecisionRef = "MOV72-REVIEW",
            EffectiveDate = Today.AddDays(30)
        });

        Assert.IsType<ViewResult>(result);
        var error = Assert.Single(controller.ModelState[string.Empty]!.Errors).ErrorMessage;
        Assert.Contains(MovementConflictRules.ReasonOf(MovementConflictRule.PromotionMeetsCrossRegimeTransfer), error, StringComparison.Ordinal);
        Assert.Contains(MovementConflictRules.ReferenceOf(cross.Id), error, StringComparison.Ordinal);
        Assert.Empty(await db.PromotionRequests.ToListAsync());
        Assert.Empty(await db.MovementChecklists.ToListAsync());
    }

    [Fact]
    public async Task Recording_a_promotion_with_nothing_in_its_way_records_it_with_its_checklist()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        db.TransferRequests.Add(Transfer(employee, ApprovalStatus.Approved, Today.AddDays(10)));
        await db.SaveChangesAsync();
        var controller = As(new PromotionRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), Mov074Payroll.For(employee).Source(), Mov074Eligibility.Evaluator(Mov074Payroll.For(employee)), Mov074Payroll.For(employee)), HrManagementRoles.HrMovements);

        var result = await controller.Create(new HR.Movements.Web.Models.PromotionRequestForm
        {
            EmployeeId = employee,
            ToGradeCode = "G4",
            ToStep = 1,
            TransitionDecisionRef = "MOV72-REVIEW",
            EffectiveDate = Today.AddDays(30)
        });

        Assert.IsType<RedirectToActionResult>(result);
        var promotion = Assert.Single(await db.PromotionRequests.ToListAsync());
        Assert.Equal(PromotionRequestStatus.Pending, promotion.Status);
        Assert.Contains(await db.MovementChecklists.Where(c => c.CorrelationId == promotion.Id).ToListAsync(),
            c => c.Step == MovementChecklistStep.RequestRecorded && c.IsCompleted);
    }

    [Fact]
    public async Task An_edit_of_a_request_approved_meanwhile_changes_nothing()
    {
        await using var db = Db();
        var secondment = new SecondmentRequest { EmployeeId = Guid.NewGuid(), HostOrg = "x", StartDate = Today, EndDate = Today.AddDays(30), Status = SecondmentStatus.Approved };
        db.SecondmentRequests.Add(secondment);
        await db.SaveChangesAsync();
        var controller = As(new SecondmentRequestsController(db, Mock.Of<IPublishEndpoint>(), Mov072GuardForTests.For(db)), HrManagementRoles.HrMovements);

        await controller.Edit(secondment.Id, new HR.Movements.Web.Models.SecondmentRequestForm
        {
            Id = secondment.Id,
            EmployeeId = Guid.NewGuid(),
            HostOrg = "y",
            StartDate = Today.AddDays(1),
            EndDate = Today.AddDays(60)
        });

        var after = await db.SecondmentRequests.AsNoTracking().SingleAsync();
        Assert.Equal((secondment.EmployeeId, Today.AddDays(30)), (after.EmployeeId, after.EndDate));
        Assert.Equal("لا يمكن تعديل طلب غير معلّق", controller.TempData["Error"]);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_is_refused_at_its_creation()
    {
        await using var db = Db();
        var controller = As(new SecondmentRequestsController(db, Mock.Of<IPublishEndpoint>(), Mov072GuardForTests.For(db)), HrManagementRoles.HrMovements);

        var form = new HR.Movements.Web.Models.SecondmentRequestForm
        {
            EmployeeId = Guid.NewGuid(),
            HostOrg = "x",
            StartDate = Today.AddDays(10),
            EndDate = Today
        };

        // PLAN-85 (P-12): the rule stands on the form's model, so the framework refuses it before the action runs.
        var refusals = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            form, new System.ComponentModel.DataAnnotations.ValidationContext(form), refusals, validateAllProperties: true));
        var refusal = Assert.Single(refusals);
        Assert.Equal(("تاريخ النهاية قبل تاريخ البداية", "EndDate"), (refusal.ErrorMessage, Assert.Single(refusal.MemberNames)));
        controller.ModelState.AddModelError("EndDate", refusal.ErrorMessage!);
        var result = await controller.Create(form);

        Assert.IsType<ViewResult>(result);
        Assert.Empty(await db.SecondmentRequests.ToListAsync());
    }
}
