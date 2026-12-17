using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Web.Controllers;
using HR.Movements.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-74 (P-4): a promotion's grade comes from Payroll. Payroll's standing (the grade in force, the day it was entered and whether that
/// day is reliable, the higher grades by scale value) on PLAN-53's harness — 15 November 2026, G5 at 4,500 and G6 at 6,500, the employee
/// in G5 by a seeded version from 1 January 2026 — and HR.Movements' rules and form against it.
/// </summary>
public sealed class Mov074GradeMappingTests
{
    private static async Task<MovementGradeStanding> StandingAsync(Iam053SalaryChangeHarness h, Guid? employee = null, DateOnly? asOf = null)
    {
        await using var db = h.Db();
        var repository = new PayrollRepository(db);
        var planner = new MovementPayPlanner(repository, h.Rules(db), h.Applier(db), h.Calendar);
        return await planner.GradeStandingAsync(employee ?? Iam053SalaryChangeHarness.Employee, asOf ?? new DateOnly(2026, 11, 15), CancellationToken.None);
    }

    [Fact]
    public async Task Payroll_answers_the_grade_the_day_it_was_entered_and_the_higher_grades_by_scale_value()
    {
        var h = await new Iam053SalaryChangeHarness().SeedAsync();

        var standing = await StandingAsync(h);

        Assert.Null(standing.Refusal);
        Assert.Equal("G5", standing.Grade!.GradeCode);
        Assert.Equal(new DateOnly(2026, 1, 1), standing.EnteredOn);
        // A seeded version: no change request applied it, so its date is not reliable (D-74-1's fallback applies).
        Assert.False(standing.EnteredOnReliable);
        Assert.Equal(["G6"], standing.HigherGrades.Select(g => g.GradeCode));
    }

    [Fact]
    public async Task A_version_inside_the_grade_continues_the_run_and_a_new_grade_starts_one_with_a_reliable_date()
    {
        var h = await new Iam053SalaryChangeHarness().SeedAsync();
        // A change inside the grade (a raise of the base) makes a new version: the run in G5 goes on from 1 January.
        Assert.True((await h.SystemChangeAsync(PayProfileChangeSource.Transfer, salary: 4800m, effectiveFrom: new DateOnly(2026, 6, 1))).Success);
        var inside = await StandingAsync(h);
        Assert.Equal(("G5", new DateOnly(2026, 1, 1), false), (inside.Grade!.GradeCode, inside.EnteredOn, inside.EnteredOnReliable));

        // A promotion's version in G6 starts a new run, applied by a decision: reliable; nothing is above G6.
        Assert.True((await h.SystemChangeAsync(PayProfileChangeSource.Promotion, PayProfileChangeKind.BaseSalaryAndGrade, salary: 6500m,
            grade: h.HigherGradeId, effectiveFrom: new DateOnly(2026, 11, 1))).Success);
        var promoted = await StandingAsync(h);
        Assert.Equal(("G6", new DateOnly(2026, 11, 1), true), (promoted.Grade!.GradeCode, promoted.EnteredOn, promoted.EnteredOnReliable));
        Assert.Empty(promoted.HigherGrades);
    }

    [Fact]
    public async Task No_profile_no_grade_or_a_grade_outside_the_scale_in_force_is_a_named_refusal()
    {
        var h = await new Iam053SalaryChangeHarness().SeedAsync();
        Assert.Equal(MovementPayMessages.NoGrade, (await StandingAsync(h, Iam053SalaryChangeHarness.OtherEmployee)).Refusal);

        await using (var db = h.Db())
        {
            var old = new SalaryScale { Code = "S-OLD", NameAr = "سلم قديم", EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), EffectiveTo = new DateTime(2020, 12, 31, 0, 0, 0, DateTimeKind.Utc) };
            var gone = new PayGrade { SalaryScale = old, GradeCode = "G-GONE", GradeNameAr = "ملغاة", BaseSalary = 3000, MinSalary = 2000, MaxSalary = 4000 };
            db.AddRange(old, gone, new EmployeePayProfile
            {
                EmployeeId = Iam053SalaryChangeHarness.OtherEmployee,
                PayGrade = gone,
                BaseSalary = 3000,
                EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(MovementPayMessages.GradeNotInForce, (await StandingAsync(h, Iam053SalaryChangeHarness.OtherEmployee)).Refusal);
    }

    [Theory]
    [InlineData("G4", null)]
    [InlineData("g3", null)]
    [InlineData("G5", PromotionGradeRules.SameGrade)]
    [InlineData("G6", PromotionGradeRules.NotHigher)]
    [InlineData("", PromotionGradeRules.TargetRequired)]
    [InlineData(null, PromotionGradeRules.TargetRequired)]
    public void The_target_must_be_one_of_the_higher_grades_and_never_the_employees_own(string? target, string? expected) =>
        Assert.Equal(expected, PromotionGradeRules.ValidateTarget("G5", ["G4", "G3"], target));

    [Fact]
    public void At_a_decision_an_old_row_or_a_grade_that_moved_refuses()
    {
        var request = new PromotionRequest { FromGradeCode = "G5", ToGradeCode = "G4" };
        Assert.Null(PromotionGradeRules.ValidateAtDecision(request, "g5"));
        Assert.Equal(PromotionGradeRules.Changed, PromotionGradeRules.ValidateAtDecision(request, "G4"));
        Assert.Equal(PromotionGradeRules.Legacy, PromotionGradeRules.ValidateAtDecision(new PromotionRequest { FromGrade = 5, ToGrade = 6 }, "G5"));
    }

    private static MovementsDbContext Db() =>
        new(new DbContextOptionsBuilder<MovementsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static PromotionRequestsController Controller(MovementsDbContext db, Mov074Payroll payroll)
    {
        var controller = new PromotionRequestsController(
            db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db), payroll.Source(), Mov074Eligibility.Evaluator(payroll), payroll);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrMovements)], "test")),
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static PromotionRequestForm Form(Guid employee, string? target) => new()
    {
        EmployeeId = employee,
        ToGradeCode = target,
        TransitionDecisionRef = "قرار 74",
        EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
    };

    [Fact]
    public async Task The_creation_reads_the_current_grade_from_Payroll_and_records_the_two_codes()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var payroll = Mov074Payroll.For(employee);

        var result = await Controller(db, payroll).Create(Form(employee, "G4"));

        Assert.IsType<RedirectToActionResult>(result);
        var promotion = Assert.Single(await db.PromotionRequests.ToListAsync());
        Assert.Equal(("G5", "الخامسة", "G4", "الرابعة", PromotionRequestStatus.Pending),
            (promotion.FromGradeCode, promotion.FromGradeNameAr, promotion.ToGradeCode, promotion.ToGradeNameAr, promotion.Status));
        Assert.Equal((0, 0), (promotion.FromGrade, promotion.ToGrade));
        Assert.Equal(1, payroll.StandingCalls);
    }

    public static TheoryData<string, string?, string> Refusals() => new()
    {
        { "own grade", "G5", PromotionGradeRules.SameGrade },
        { "not higher", "G6", PromotionGradeRules.NotHigher },
        { "no target", null, PromotionGradeRules.TargetRequired },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task The_creation_refuses_a_target_Payroll_does_not_list_as_higher(string name, string? target, string expected)
    {
        await using var db = Db();
        var employee = Guid.NewGuid();

        var result = await Controller(db, Mov074Payroll.For(employee)).Create(Form(employee, target));

        var view = Assert.IsType<ViewResult>(result);
        Assert.Empty(await db.PromotionRequests.ToListAsync());
        var field = view.ViewData.ModelState[nameof(PromotionRequestForm.ToGradeCode)];
        Assert.True(field is not null, name);
        Assert.Equal(expected, Assert.Single(field!.Errors).ErrorMessage);
    }

    [Fact]
    public async Task The_creation_refuses_by_name_when_Payroll_is_silent_or_has_no_grade_and_never_guesses()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();

        var silent = await Controller(db, new Mov074Payroll()).Create(Form(employee, "G4"));
        var noGrade = await Controller(db, new Mov074Payroll
        {
            Standing = new HRManagement.SharedKernel.Employment.MovementGradeStandingAnswer(employee, MovementPayMessages.NoGrade, null, null, null, false, []),
        }).Create(Form(employee, "G4"));

        Assert.Equal(PromotionGradeRules.Unavailable, Assert.Single(((ViewResult)silent).ViewData.ModelState[string.Empty]!.Errors).ErrorMessage);
        Assert.Equal(MovementPayMessages.NoGrade, Assert.Single(((ViewResult)noGrade).ViewData.ModelState[string.Empty]!.Errors).ErrorMessage);
        Assert.Empty(await db.PromotionRequests.ToListAsync());
    }

    [Fact]
    public async Task An_approval_refuses_an_old_row_and_a_grade_that_moved_since_the_request()
    {
        await using var db = Db();
        var employee = Guid.NewGuid();
        var old = new PromotionRequest { EmployeeId = employee, FromGrade = 5, ToGrade = 6, TransitionDecisionRef = "قديم", EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow), SourceLegalRegimeId = "law50", RequestedBy = Guid.NewGuid() };
        var moved = new PromotionRequest { EmployeeId = employee, FromGradeCode = "G6", ToGradeCode = "G4", TransitionDecisionRef = "جديد", EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow), SourceLegalRegimeId = "law50", RequestedBy = Guid.NewGuid() };
        db.PromotionRequests.AddRange(old, moved);
        await db.SaveChangesAsync();
        var payroll = Mov074Payroll.For(employee);

        foreach (var (id, expected) in new[] { (old.Id, PromotionGradeRules.Legacy), (moved.Id, PromotionGradeRules.Changed) })
        {
            var controller = Controller(db, payroll);
            controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrManagementApprover)], "test"));
            await controller.Approve(id);
            Assert.Equal(expected, controller.TempData["Error"]);
        }

        Assert.All(await db.PromotionRequests.ToListAsync(), p => Assert.Equal(PromotionRequestStatus.Pending, p.Status));
    }
}
