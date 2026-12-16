using System.Reflection;
using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Sagas;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Delegation;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.SeparationOfDuties;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using HRManagement.UnitTests.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-74 (P-10): a promotion and a delegation can be rejected (the approver, a pending request) and cancelled (the recorder), each with a
/// required reason the server checks, stored with who and when; a promotion's hold is released, an active delegation's end reaches HR.Core;
/// the new states are closed for the conflict rules, the constraints and the reports; the checklist closes with the decision.
/// </summary>
public sealed class Mov074RejectCancelTests
{
    private static readonly Guid Recorder = Guid.Parse("74f00000-0000-4000-8000-000000000001");
    private static readonly Guid Approver = Guid.Parse("74f00000-0000-4000-8000-000000000002");
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed class Acting(ApprovalActing acting) : IApprovalActingContext
    {
        public Task<ApprovalActing> GetAsync(IReadOnlyCollection<string> directRoles, string delegatedRole, string entityType, CancellationToken ct = default) =>
            Task.FromResult(acting);
    }

    private static T As<T>(T controller, Guid user, string role) where T : Controller
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString("D")), new Claim(ClaimTypes.Role, role)], "test")),
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static PromotionRequestsController Promotions(MovementsDbContext db, OutboxOrderProbe probe, Guid user, string role, ApprovalActing? acting = null)
    {
        var payroll = new Mov074Payroll();
        return As(new PromotionRequestsController(db, probe.Publish, new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), payroll.Source(),
            Mov074Eligibility.Evaluator(payroll), payroll, acting is null ? null : new Acting(acting)), user, role);
    }

    private static DelegationRequestsController Delegations(MovementsDbContext db, OutboxOrderProbe probe, Guid user, string role) =>
        As(new DelegationRequestsController(db, probe.Publish, Mov072GuardForTests.For(db)), user, role);

    private static async Task<(MovementsDbContext Db, OutboxOrderProbe Probe, PromotionRequest Promotion)> PromotionAsync(
        PromotionRequestStatus status, PromotionHoldState hold = PromotionHoldState.None)
    {
        var probe = new OutboxOrderProbe();
        var db = new MovementsDbContext(probe.InMemoryOptions<MovementsDbContext>());
        var promotion = new PromotionRequest
        {
            EmployeeId = Guid.NewGuid(),
            SourceLegalRegimeId = "law50",
            FromGradeCode = "G5",
            ToGradeCode = "G4",
            TransitionDecisionRef = "قرار 74",
            EffectiveDate = Today,
            Status = status,
            RequestedBy = Recorder,
            HoldState = hold,
        };
        db.PromotionRequests.Add(promotion);
        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Promotion, promotion.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();
        probe.Clear();
        return (db, probe, promotion);
    }

    private static async Task<(MovementsDbContext Db, OutboxOrderProbe Probe, DelegationRequest Delegation)> DelegationAsync(DelegationRequestStatus status)
    {
        var probe = new OutboxOrderProbe();
        var db = new MovementsDbContext(probe.InMemoryOptions<MovementsDbContext>());
        var delegation = new DelegationRequest
        {
            EmployeeId = Guid.NewGuid(),
            HostOrg = "جهة مضيفة",
            StartDate = Today.AddDays(-10),
            EndDate = Today.AddMonths(2),
            Status = status,
            RequestedBy = Recorder,
        };
        db.DelegationRequests.Add(delegation);
        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Delegation, delegation.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();
        probe.Clear();
        return (db, probe, delegation);
    }

    [Theory]
    [InlineData(typeof(PromotionRequestsController))]
    [InlineData(typeof(DelegationRequestsController))]
    public void Reject_is_the_approvers_and_cancel_the_recorders_each_a_post_with_its_antiforgery_token(Type controller)
    {
        var reject = controller.GetMethod("Reject")!;
        var cancel = controller.GetMethod("Cancel")!;
        Assert.Equal(HrManagementPolicies.HrManagementApprove, reject.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Contains(reject.GetCustomAttributes(), a => a.GetType().Name == "ModulePolicyOverrideAttribute");
        Assert.Equal(HrManagementPolicies.HrMovementsWrite, cancel.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.All(new[] { reject, cancel }, m =>
        {
            Assert.NotNull(m.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        });
    }

    [Fact]
    public async Task A_rejected_promotion_stores_its_reason_who_and_when_and_closes_its_checklist()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Pending);
        await using var _ = db;

        await Promotions(db, probe, Approver, HrManagementRoles.HrManagementApprover).Reject(promotion.Id, "  لا تتوفر الشروط  ");

        var stored = await db.PromotionRequests.AsNoTracking().SingleAsync();
        Assert.Equal((PromotionRequestStatus.Rejected, "لا تتوفر الشروط", (Guid?)Approver), (stored.Status, stored.RejectionReason, stored.RejectedBy));
        Assert.NotNull(stored.RejectedAt);
        Assert.All(await db.MovementChecklists.AsNoTracking().Where(c => !c.IsCompleted).ToListAsync(), c => Assert.False(c.IsRequired));
        Assert.False(MovementConflictRules.IsOpen(OpenMovement.From(stored), Today));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_reason_is_refused_by_the_server_whatever_the_form_sent(string? reason)
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Pending);
        await using var _ = db;
        var reject = Promotions(db, probe, Approver, HrManagementRoles.HrManagementApprover);
        var cancel = Promotions(db, probe, Recorder, HrManagementRoles.HrMovements);

        await reject.Reject(promotion.Id, reason);
        await cancel.Cancel(promotion.Id, reason);

        Assert.Equal(MovementWorkflowRules.RejectionReasonRequired, reject.TempData["Error"]);
        Assert.Equal(MovementWorkflowRules.CancellationReasonRequired, cancel.TempData["Error"]);
        Assert.Equal(PromotionRequestStatus.Pending, (await db.PromotionRequests.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(probe.Log);
    }

    [Fact]
    public async Task The_creator_and_a_delegate_acting_for_the_subject_cannot_reject()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Pending);
        await using var _ = db;

        var creator = Promotions(db, probe, Recorder, HrManagementRoles.HrManagementApprover);
        await creator.Reject(promotion.Id, "سبب");
        var subject = Promotions(db, probe, Approver, HrManagementRoles.HrManagementApprover, new ApprovalActing(Approver, null, false,
            new ActiveDelegation(Guid.NewGuid(), Guid.NewGuid(), promotion.EmployeeId, "الأصيل", HrManagementRoles.HrManagementApprover, null, DateTime.UtcNow.AddDays(1), null)));
        await subject.Reject(promotion.Id, "سبب");

        Assert.NotNull(creator.TempData["Error"]);
        Assert.NotNull(subject.TempData["Error"]);
        Assert.Equal(PromotionRequestStatus.Pending, (await db.PromotionRequests.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Cancelling_an_approved_promotion_releases_its_hold_in_the_same_save()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Approved, PromotionHoldState.Held);
        await using var _ = db;

        await Promotions(db, probe, Recorder, HrManagementRoles.HrMovements).Cancel(promotion.Id, "عدل عن الترفيع");

        var stored = await db.PromotionRequests.AsNoTracking().SingleAsync();
        Assert.Equal((PromotionRequestStatus.Cancelled, true, "عدل عن الترفيع", PromotionHoldState.Released),
            (stored.Status, stored.IsCancelled, stored.CancellationReason, stored.HoldState));
        Assert.Equal(["publish:IReleasePromotionPosition", "save"], probe.Log);
        Assert.False(MovementConflictRules.IsOpen(OpenMovement.From(stored), Today));
    }

    [Theory]
    [InlineData(PromotionRequestStatus.Executed)]
    [InlineData(PromotionRequestStatus.Rejected)]
    public async Task An_executed_or_rejected_promotion_has_no_cancel(PromotionRequestStatus status)
    {
        var (db, probe, promotion) = await PromotionAsync(status);
        await using var _ = db;
        var controller = Promotions(db, probe, Recorder, HrManagementRoles.HrMovements);

        await controller.Cancel(promotion.Id, "سبب");

        Assert.Equal("لا يمكن إلغاء الطلب في حالته الحالية", controller.TempData["Error"]);
        Assert.Equal(status, (await db.PromotionRequests.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task A_promotion_whose_execution_runs_is_cancelled_through_its_intervention_not_its_page()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Approved, PromotionHoldState.Held);
        await using var _ = db;
        promotion = await db.PromotionRequests.SingleAsync();
        promotion.ExecutionId = promotion.Id;
        promotion.ExecutionAttempt = 1;
        db.PromotionSagaStates.Add(new PromotionSagaState { CorrelationId = promotion.Id, CurrentState = "AwaitingIntervention", PromotionRequestId = promotion.Id });
        await db.SaveChangesAsync();
        probe.Clear();
        var controller = Promotions(db, probe, Recorder, HrManagementRoles.HrMovements);

        await controller.Cancel(promotion.Id, "سبب");

        Assert.Equal(HR.Movements.Infrastructure.Services.PromotionClosing.RunningCancelThroughIntervention, controller.TempData["Error"]);
        Assert.Equal(PromotionRequestStatus.Approved, (await db.PromotionRequests.AsNoTracking().SingleAsync()).Status);
    }

    /// <summary>
    /// Review H1: once Payroll has applied (the saga completed) and before the final event marks the request executed, neither a
    /// cancellation nor a second execution passes — the request stays approved and nothing is released.
    /// </summary>
    [Fact]
    public async Task A_promotion_Payroll_has_applied_is_neither_cancelled_nor_executed_again_before_its_final_event_lands()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Approved, PromotionHoldState.Held);
        await using var _ = db;
        promotion = await db.PromotionRequests.SingleAsync();
        promotion.ExecutionId = promotion.Id;
        promotion.ExecutionAttempt = 1;
        promotion.ExecutionRequestedAt = DateTime.UtcNow.AddMinutes(-1);
        db.PromotionSagaStates.Add(new PromotionSagaState { CorrelationId = promotion.Id, CurrentState = "Completed", PromotionRequestId = promotion.Id });
        await db.SaveChangesAsync();
        probe.Clear();

        var cancel = Promotions(db, probe, Recorder, HrManagementRoles.HrMovements);
        await cancel.Cancel(promotion.Id, "سبب");
        var execute = Promotions(db, probe, Recorder, HrManagementRoles.HrMovements);
        await execute.Execute(promotion.Id);

        Assert.Equal(PromotionExecution.Applied, cancel.TempData["Error"]);
        Assert.Equal(PromotionExecution.Applied, execute.TempData["Error"]);
        var after = await db.PromotionRequests.AsNoTracking().SingleAsync();
        Assert.Equal((PromotionRequestStatus.Approved, false, PromotionHoldState.Held, 1), (after.Status, after.IsCancelled, after.HoldState, after.ExecutionAttempt));
        Assert.Empty(probe.Log);
    }

    /// <summary>
    /// Review H1 and M3: what blocks a new execution or a cancellation — a staged start within its grace, a running saga, a completed one;
    /// not a cancelled saga, and not a start whose saga never appeared after the grace (the saga refuses that start if it comes later).
    /// </summary>
    [Theory]
    [InlineData(null, 1, true)]
    [InlineData(null, 16, false)]
    [InlineData("AwaitingParties", 60, true)]
    [InlineData("AwaitingIntervention", 60, true)]
    [InlineData("Compensating", 60, true)]
    [InlineData("Completed", 60, true)]
    [InlineData("Cancelled", 1, false)]
    public void An_attempt_blocks_until_its_saga_is_cancelled_or_its_start_is_lost(string? state, int minutesAgo, bool blocks)
    {
        var now = DateTime.UtcNow;
        var request = new PromotionRequest { ExecutionId = Guid.NewGuid(), ExecutionAttempt = 1, ExecutionRequestedAt = now.AddMinutes(-minutesAgo) };
        var saga = state is null ? null : new PromotionSagaState { CorrelationId = request.ExecutionId!.Value, CurrentState = state };

        Assert.Equal(blocks, PromotionExecution.Blocking(request, saga, now) is not null);
        Assert.Null(PromotionExecution.Blocking(new PromotionRequest(), null, now));
        if (state == "Completed")
            Assert.Equal(PromotionExecution.Applied, PromotionExecution.Blocking(request, saga, now));
    }

    /// <summary>
    /// Review L1: the execution reads Payroll's estimate again and starts nothing when it is not the approved one (a month settled since the
    /// approval moved its start): the request stays approved with its hold, and the page names the way out.
    /// </summary>
    [Fact]
    public async Task An_execution_whose_estimate_changed_since_the_approval_starts_nothing()
    {
        var (db, probe, promotion) = await PromotionAsync(PromotionRequestStatus.Approved, PromotionHoldState.Held);
        await using var _ = db;
        promotion = await db.PromotionRequests.SingleAsync();
        promotion.EffectiveDate = Today.AddDays(-1);
        promotion.PayEstimateNewGradeCode = "G4";
        promotion.PayEstimateNewBase = 550_000m;
        promotion.PayEstimateStartsFrom = new DateOnly(Today.Year, Today.Month, 1);
        promotion.PayEstimatedAt = DateTime.UtcNow.AddDays(-2);
        foreach (var step in await db.MovementChecklists.ToListAsync())
            MovementWorkflowRules.MarkStep(step, Approver, "test");
        await db.SaveChangesAsync();
        probe.Clear();
        var payroll = Mov074Payroll.For(promotion.EmployeeId);
        payroll.Estimate = new MovementPayEstimate(true, new MovementPayPreviewAnswer(promotion.EmployeeId, null, "G5", 500_000m, "G4", 550_000m, 50_000m, true,
            new DateOnly(Today.Year, Today.Month, 1).AddMonths(1), true, 50_000m, new DateOnly(Today.Year, Today.Month, 1), null));
        var controller = As(new PromotionRequestsController(db, probe.Publish, new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), payroll.Source(),
            Mov074Eligibility.Evaluator(payroll), payroll), Recorder, HrManagementRoles.HrMovements);

        await controller.Execute(promotion.Id);

        Assert.Equal(PromotionPayEstimate.ChangedSinceApproval, controller.TempData["Error"]);
        var after = await db.PromotionRequests.AsNoTracking().SingleAsync();
        Assert.Equal((PromotionRequestStatus.Approved, PromotionHoldState.Held, (Guid?)null), (after.Status, after.HoldState, after.ExecutionId));
        Assert.DoesNotContain(probe.Log, l => l.Contains("IStartPromotionSaga", StringComparison.Ordinal));
        Assert.True(PromotionPayEstimate.MatchesApproval(after, new MovementPayEstimate(true, payroll.Estimate.Answer! with { StartsFrom = after.PayEstimateStartsFrom })));
    }

    [Fact]
    public async Task A_delegation_is_rejected_with_its_reason_and_an_active_one_cancelled_ends_HR_Cores_record()
    {
        var (pending, pendingProbe, d1) = await DelegationAsync(DelegationRequestStatus.Pending);
        await using (pending)
        {
            await Delegations(pending, pendingProbe, Approver, HrManagementRoles.HrManagementApprover).Reject(d1.Id, "لا حاجة");
            var stored = await pending.DelegationRequests.AsNoTracking().SingleAsync();
            Assert.Equal((DelegationRequestStatus.Rejected, "لا حاجة", (Guid?)Approver), (stored.Status, stored.RejectionReason, stored.RejectedBy));
            Assert.False(MovementConflictRules.IsOpen(OpenMovement.From(stored), Today));
        }

        var (active, activeProbe, d2) = await DelegationAsync(DelegationRequestStatus.Active);
        await using (active)
        {
            await Delegations(active, activeProbe, Recorder, HrManagementRoles.HrMovements).Cancel(d2.Id, "انتهت الحاجة");
            var stored = await active.DelegationRequests.AsNoTracking().SingleAsync();
            Assert.Equal((DelegationRequestStatus.Cancelled, true, "انتهت الحاجة"), (stored.Status, stored.IsCancelled, stored.CancellationReason));
            Assert.Equal(["publish:IDelegationEnded", "save"], activeProbe.Log);
            Assert.False(MovementConflictRules.IsOpen(OpenMovement.From(stored), Today));
        }

        var (approved, approvedProbe, d3) = await DelegationAsync(DelegationRequestStatus.Approved);
        await using (approved)
        {
            await Delegations(approved, approvedProbe, Recorder, HrManagementRoles.HrMovements).Cancel(d3.Id, "عدل عنه");
            Assert.Equal(DelegationRequestStatus.Cancelled, (await approved.DelegationRequests.AsNoTracking().SingleAsync()).Status);
            Assert.Equal(["save"], approvedProbe.Log);
        }
    }

    [Fact]
    public void The_new_states_are_added_at_the_end_and_no_list_of_open_states_names_them()
    {
        Assert.Equal((4, 4, 5), ((int)PromotionRequestStatus.Rejected, (int)DelegationRequestStatus.Rejected, (int)DelegationRequestStatus.Cancelled));
        Assert.Equal((0, 1, 2, 3), ((int)PromotionRequestStatus.Pending, (int)PromotionRequestStatus.Approved, (int)PromotionRequestStatus.Executed, (int)PromotionRequestStatus.Cancelled));
        // PLAN-72's constraints and the reports name the open states by number: (1, 2) for the temporary movements, (0, 1) for a promotion.
        var migration = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "src/Services/HRMovements/HR.Movements.Infrastructure/Migrations/20261214123803_MOV072_OneOpenTransfer.cs"));
        Assert.Contains("(\"Status\" IN (1, 2) AND NOT \"IsCancelled\")", migration, StringComparison.Ordinal);
        var report = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts/mov072-blocked-report.ps1"));
        Assert.Contains("o.kind = 'promotion' AND o.s IN (0, 1)", report, StringComparison.Ordinal);
        Assert.DoesNotContain("IN (0, 1, 4", report, StringComparison.Ordinal);
        foreach (var check in new[] { "AcIam50VpsChecks.cs", "AcMov72VpsChecks.cs" })
        {
            var text = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "src/Tests/HRManagement.AcceptanceTests", check));
            Assert.DoesNotContain("IN (1, 2, 4", text, StringComparison.Ordinal);
            Assert.DoesNotContain("IN (1, 2, 5", text, StringComparison.Ordinal);
        }
    }
}
