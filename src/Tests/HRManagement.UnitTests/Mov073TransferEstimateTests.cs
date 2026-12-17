using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Consumers;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web;
using HR.Movements.Web.Controllers;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Delegation;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-73 (P-8, P-9): the approver decides with Payroll's estimate, stored with the approval; nobody types the effect. A transfer that names a
/// grade is not approved without its estimate (Payroll not answering, or refusing by the grade's bounds); one without a grade needs none. The
/// execution has no amount field and the free financial impact's entry is gone; the impact is a read model of what Payroll applied.
/// </summary>
public sealed class Mov073TransferEstimateTests
{
    private static readonly Guid Approver = Guid.Parse("73f00000-0000-4000-8000-000000000001");
    private static readonly Guid Creator = Guid.Parse("73f00000-0000-4000-8000-000000000002");

    private sealed class FakeEstimates(MovementPayEstimate answer) : IMovementPayEstimateClient
    {
        public int Calls { get; private set; }

        public Task<MovementPayEstimate> EstimateAsync(Guid employeeId, string targetGradeCode, DateOnly effectiveDate, Guid toOrgUnitId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(answer);
        }

        public Task<IReadOnlyList<MovementPayGradeOption>?> GradesAsync(DateOnly asOf, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MovementPayGradeOption>?>([new MovementPayGradeOption("G4", "الرابعة", 550_000m, 450_000m, 650_000m)]);

        public Task<MovementGradeStandingAnswer?> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct) =>
            Task.FromResult<MovementGradeStandingAnswer?>(null);

        public Task<MovementPayEstimate> EstimatePromotionAsync(
            Guid employeeId, string fromGradeCode, string toGradeCode, DateOnly effectiveDate, CancellationToken ct) => Task.FromResult(answer);
    }

    private sealed class Direct : IApprovalActingContext
    {
        public Task<ApprovalActing> GetAsync(IReadOnlyCollection<string> directRoles, string delegatedRole, string entityType, CancellationToken ct = default) =>
            Task.FromResult(new ApprovalActing(Approver, null, true, null));
    }

    private static MovementsDbContext Db() =>
        new(new DbContextOptionsBuilder<MovementsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static TransferRequestsController Controller(MovementsDbContext db, IMovementPayEstimateClient estimates)
    {
        var controller = new TransferRequestsController(
            db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), new Direct(), estimates);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Approver.ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrManagementApprover)], "Test")),
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static async Task<TransferRequest> TransferAsync(MovementsDbContext db, string? targetGrade)
    {
        var transfer = new TransferRequest
        {
            EmployeeId = Guid.NewGuid(),
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
            EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = ApprovalStatus.Pending,
            RequestedBy = Creator,
            TargetPayGradeCode = targetGrade,
        };
        db.TransferRequests.Add(transfer);
        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Transfer, transfer.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();
        return transfer;
    }

    private static readonly MovementPayPreviewAnswer Rise = new(
        Guid.Empty, null, "G5", 400_000m, "G4", 550_000m, 150_000m, true, new DateOnly(2026, 12, 1), true, 75_000m,
        new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 30));

    [Fact]
    public async Task A_transfer_to_a_grade_is_approved_with_Payrolls_estimate_stored_with_the_approval()
    {
        await using var db = Db();
        var transfer = await TransferAsync(db, "G4");
        var estimates = new FakeEstimates(new MovementPayEstimate(true, Rise));

        await Controller(db, estimates).Approve(transfer.Id);

        var stored = await db.TransferRequests.AsNoTracking().SingleAsync(t => t.Id == transfer.Id);
        Assert.Equal(ApprovalStatus.Approved, stored.Status);
        Assert.Equal(1, estimates.Calls);
        Assert.Equal(("G5", 400_000m, "G4", 550_000m, 150_000m, new DateOnly(2026, 12, 1), 75_000m, true),
            (stored.PayEstimateCurrentGradeCode, stored.PayEstimateCurrentBase!.Value, stored.PayEstimateNewGradeCode, stored.PayEstimateNewBase!.Value,
             stored.PayEstimateDifference!.Value, stored.PayEstimateStartsFrom!.Value, stored.PayEstimatePendingAmount!.Value, stored.PayEstimateSkipsSettledMonth));
        Assert.NotNull(stored.PayEstimatedAt);
        var view = TransferPayEstimateView.Stored(stored);
        Assert.Equal((TransferPayEstimateState.Rise, 150_000m), (view.State, view.Difference!.Value));
    }

    [Fact]
    public async Task Payroll_not_answering_refuses_the_approval_of_a_transfer_that_names_a_grade_and_guesses_nothing()
    {
        await using var db = Db();
        var transfer = await TransferAsync(db, "G4");
        var controller = Controller(db, new FakeEstimates(MovementPayEstimate.Unavailable));

        await controller.Approve(transfer.Id);

        Assert.Equal(TransferPayEstimateView.UnavailableText, controller.TempData["Error"]);
        var stored = await db.TransferRequests.AsNoTracking().SingleAsync(t => t.Id == transfer.Id);
        Assert.Equal((ApprovalStatus.Pending, (DateTime?)null), (stored.Status, stored.PayEstimatedAt));
        Assert.Equal(0, await db.TransferApprovals.CountAsync());
    }

    [Fact]
    public async Task A_result_outside_the_grades_bounds_refuses_the_approval_with_Payrolls_reason()
    {
        await using var db = Db();
        var transfer = await TransferAsync(db, "G4");
        const string Bounds = "الراتب المقترح خارج حدود الدرجة G4: الحد الأدنى 450000 والحد الأعلى 650000";
        var refused = new MovementPayPreviewAnswer(Guid.Empty, Bounds, null, null, null, null, null, false, null, false, null, null, null);
        var controller = Controller(db, new FakeEstimates(new MovementPayEstimate(true, refused)));

        await controller.Approve(transfer.Id);

        Assert.Equal(Bounds, controller.TempData["Error"]);
        Assert.Equal(ApprovalStatus.Pending, (await db.TransferRequests.AsNoTracking().SingleAsync(t => t.Id == transfer.Id)).Status);
    }

    [Fact]
    public async Task A_transfer_inside_the_same_grade_is_approved_without_an_estimate()
    {
        await using var db = Db();
        var transfer = await TransferAsync(db, null);
        var estimates = new FakeEstimates(MovementPayEstimate.Unavailable);

        await Controller(db, estimates).Approve(transfer.Id);

        var stored = await db.TransferRequests.AsNoTracking().SingleAsync(t => t.Id == transfer.Id);
        Assert.Equal((ApprovalStatus.Approved, (DateTime?)null, 0), (stored.Status, stored.PayEstimatedAt, estimates.Calls));
        Assert.Equal(TransferPayEstimateState.SameGrade, TransferPayEstimateView.Stored(stored).State);
    }

    [Fact]
    public async Task The_panel_says_what_the_estimate_says_and_never_shows_a_decrease()
    {
        var pending = new TransferRequest { Id = Guid.NewGuid(), TargetPayGradeCode = "G4" };
        Assert.Equal(TransferPayEstimateState.Unavailable, TransferPayEstimateView.Live(pending, MovementPayEstimate.Unavailable).State);
        Assert.Equal(TransferPayEstimateState.Rise, TransferPayEstimateView.Live(pending, new MovementPayEstimate(true, Rise)).State);
        var same = Rise with { NewBase = 400_000m, Difference = 0m };
        Assert.Equal(TransferPayEstimateState.NoBaseChange, TransferPayEstimateView.Live(pending, new MovementPayEstimate(true, same)).State);
        Assert.Equal(TransferPayEstimateState.SameGrade, TransferPayEstimateView.Live(new TransferRequest { Id = Guid.NewGuid() }, MovementPayEstimate.Unavailable).State);
        Assert.Equal(8, TransferPayEstimateView.Live(pending, MovementPayEstimate.Unavailable).Reference.Length);
        Assert.DoesNotContain(Enum.GetNames<TransferPayEstimateState>(), n => n.Contains("Decrease", StringComparison.Ordinal));
        await Task.CompletedTask;
    }

    [Fact]
    public void The_execution_takes_no_amount_and_the_free_financial_impact_entry_is_gone()
    {
        var execute = Assert.Single(typeof(TransferRequestsController).GetMethods(), m => m.Name == nameof(TransferRequestsController.Execute));
        Assert.Equal(["id", "shownConflicts"], execute.GetParameters().Select(p => p.Name!));
        Assert.DoesNotContain(typeof(TransferFinancialImpactsController).GetMethods(), m => m.Name == "Create");
        Assert.Null(typeof(TransferFinancialImpactsController).Assembly.GetType("HR.Movements.Web.Models.TransferFinancialImpactForm"));
    }

    private static ConsumeContext<IMovementPayEffectApplied> Effect(Guid request, string outcome, DateTime at, decimal before = 400_000m, decimal after = 550_000m)
    {
        var message = new Mock<IMovementPayEffectApplied>();
        message.SetupGet(m => m.MovementType).Returns("Transfer");
        message.SetupGet(m => m.MovementRequestId).Returns(request);
        message.SetupGet(m => m.Outcome).Returns(outcome);
        message.SetupGet(m => m.OccurredAt).Returns(at);
        message.SetupGet(m => m.BaseSalaryBefore).Returns(before);
        message.SetupGet(m => m.BaseSalaryAfter).Returns(after);
        message.SetupGet(m => m.AppliedFrom).Returns(new DateOnly(2026, 12, 1));
        message.SetupGet(m => m.PendingRetroAmount).Returns(75_000m);
        var context = new Mock<ConsumeContext<IMovementPayEffectApplied>>();
        context.SetupGet(c => c.Message).Returns(message.Object);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    [Fact]
    public async Task The_read_model_is_one_row_per_request_updated_by_newer_messages_only()
    {
        await using var db = Db();
        var transfer = await TransferAsync(db, "G4");
        db.TransferFinancialImpacts.Add(new TransferFinancialImpact
        {
            TransferRequestId = transfer.Id,
            EmployeeId = transfer.EmployeeId,
            SalaryChange = 50_000m,
            Notes = "أُدخل يدوياً",
            CalculatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        var consumer = new MovementPayEffectAppliedConsumer(db, NullLogger<MovementPayEffectAppliedConsumer>.Instance);
        var applied = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

        await consumer.Consume(Effect(transfer.Id, "Applied", applied));
        await consumer.Consume(Effect(transfer.Id, "Applied", applied));
        var payroll = await db.TransferFinancialImpacts.AsNoTracking().SingleAsync(i => i.Origin == TransferFinancialImpactOrigin.AppliedByPayroll);
        Assert.Equal(("Applied", 150_000m, 550_000m, 75_000m), (payroll.PayrollOutcome, payroll.SalaryChange, payroll.NewBaseSalary!.Value, payroll.PendingRetroAmount!.Value));

        await consumer.Consume(Effect(transfer.Id, "Compensated", applied.AddHours(1), before: 550_000m, after: 400_000m));
        await consumer.Consume(Effect(transfer.Id, "Applied", applied));
        payroll = await db.TransferFinancialImpacts.AsNoTracking().SingleAsync(i => i.Origin == TransferFinancialImpactOrigin.AppliedByPayroll);
        Assert.Equal("Compensated", payroll.PayrollOutcome);

        // The row entered by hand before PLAN-73 is untouched, and marked so.
        var byHand = await db.TransferFinancialImpacts.AsNoTracking().SingleAsync(i => i.Origin == TransferFinancialImpactOrigin.EnteredByHandBeforePlan73);
        Assert.Equal(50_000m, byHand.SalaryChange);
        Assert.Equal(2, await db.TransferFinancialImpacts.CountAsync());
    }
}
