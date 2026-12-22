using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-74 (P-5, D-MOV-3, D-74-1, D-74-3): a promotion's eligibility from the employee's service regime in the legal pack — the time in the
/// grade up to the decision's date, a vacant funded position where the regime asks for one, the evaluation's switch — every failed check
/// returned with its measure and its source, a failure to know refusing, and a hook for a later check.
/// </summary>
public sealed class Mov074EligibilityTests
{
    private static readonly DateOnly Effective = new(2026, 12, 16);

    private static PromotionRequest Request(string regime = "law50") => new()
    {
        EmployeeId = Guid.NewGuid(),
        SourceLegalRegimeId = regime,
        FromGradeCode = "G5",
        ToGradeCode = "G4",
        TransitionDecisionRef = "قرار 74",
        EffectiveDate = Effective,
    };

    private static Mov074Payroll Since(DateOnly entered, bool reliable = true) => new()
    {
        Standing = Mov074Payroll.InGrade(Guid.Empty, since: entered, reliable: reliable),
    };

    private static Task<PromotionEligibilityResult> EvaluateAsync(
        PromotionRequest request, Mov074Payroll payroll, Mov074HrCore? core = null, bool requireEvaluation = false, params IPromotionEligibilityCheck[] extra) =>
        Mov074Eligibility.Evaluator(payroll, core, requireEvaluation, extra).EvaluateAsync(request, Effective, null, CancellationToken.None);

    [Theory]
    [InlineData("2024-12-16", "2026-12-16", 24)]
    [InlineData("2024-12-17", "2026-12-16", 23)]
    [InlineData("2024-02-29", "2026-02-28", 24)]
    [InlineData("2024-02-29", "2026-02-27", 23)]
    [InlineData("2023-03-31", "2025-02-28", 23)]
    [InlineData("2026-12-16", "2026-12-15", 0)]
    public void Whole_months_count_a_month_on_the_same_day_and_a_month_end_on_a_shorter_months_last_day(string from, string to, int months) =>
        Assert.Equal(months, PromotionEligibilityRules.WholeMonths(DateOnly.Parse(from), DateOnly.Parse(to)));

    [Fact]
    public async Task Exactly_the_required_months_to_the_day_pass_and_a_day_less_fails_with_its_measure_and_source()
    {
        var exact = await EvaluateAsync(Request(), Since(new DateOnly(2024, 12, 16)));
        var tenure = Assert.Single(exact.Outcomes, o => o.Rule == PromotionEligibilityRules.TenureRule);
        Assert.True(tenure.Passed);
        Assert.Equal("24 شهراً", tenure.Required);
        Assert.Contains("promotion_rules.min_tenure_months", tenure.Source, StringComparison.Ordinal);
        Assert.Contains("law50", tenure.Source, StringComparison.Ordinal);

        var short1 = await EvaluateAsync(Request(), Since(new DateOnly(2024, 12, 17)));
        var failed = Assert.Single(short1.Failed);
        Assert.Equal(PromotionEligibilityRules.TenureRule, failed.Rule);
        Assert.StartsWith("23 شهراً منذ 2024-12-17", failed.Found, StringComparison.Ordinal);
        Assert.Equal("مدة الإشغال في الدرجة 23 شهراً، وأقل من 24 شهراً التي يطلبها نظام الخدمة law50", failed.Refusal);
    }

    [Fact]
    public async Task The_time_is_measured_to_the_decisions_date_not_to_the_day_of_the_click()
    {
        // Entered 23 months before today, the decision dated a month ahead: 24 months on its date.
        var request = Request();
        request.EffectiveDate = Effective.AddMonths(1);
        var result = await EvaluateAsync(request, Since(Effective.AddMonths(-23)));
        Assert.True(result.Passed, string.Join(" | ", result.Reasons));
    }

    [Fact]
    public async Task Without_a_reliable_date_the_hire_date_is_used_and_the_outcome_says_so()
    {
        var core = new Mov074HrCore { ServiceStart = Effective.AddYears(-3) };
        // The grade's version is a seeded one dated 6 months ago: by it, 6 months; by the hire date, 36.
        var result = await EvaluateAsync(Request(), Since(Effective.AddMonths(-6), reliable: false), core);

        var tenure = Assert.Single(result.Outcomes, o => o.Rule == PromotionEligibilityRules.TenureRule);
        Assert.True(tenure.Passed);
        Assert.Equal(PromotionEligibilityRules.FromHireDate, tenure.Notice);
        Assert.StartsWith("36 شهراً", tenure.Found, StringComparison.Ordinal);
        Assert.Contains(result.Notices, n => n.Contains(PromotionEligibilityRules.FromHireDate, StringComparison.Ordinal));

        // With a reliable date the hire date is never asked.
        var reliable = await EvaluateAsync(Request(), Since(Effective.AddMonths(-30)), new Mov074HrCore { Silent = true, FreePosition = null });
        Assert.Null(Assert.Single(reliable.Outcomes, o => o.Rule == PromotionEligibilityRules.TenureRule).Notice);
    }

    [Fact]
    public async Task A_failure_to_know_refuses_with_its_own_text_never_a_pass()
    {
        var payrollSilent = await EvaluateAsync(Request(), new Mov074Payroll());
        Assert.Equal(PromotionEligibilityRules.TenureUnreadable, Assert.Single(payrollSilent.Failed).Refusal);

        var coreSilent = await EvaluateAsync(Request(), Since(Effective.AddMonths(-6), reliable: false), new Mov074HrCore { Silent = true });
        Assert.Equal([PromotionEligibilityRules.TenureUnreadable, PromotionEligibilityRules.VacancyUnreadable], coreSilent.Reasons);
    }

    [Theory]
    [InlineData("law50", true)]
    [InlineData("law53", true)]
    [InlineData("special_banking", false)]
    [InlineData("special_judiciary", false)]
    public async Task Each_regime_of_the_pack_is_measured_by_its_own_entry(string regime, bool passesAtThirtyMonths)
    {
        var rule = ServiceRegimePromotionRules.GetRules(regime)!;
        Assert.True(rule.RequiresVacancy);
        var result = await EvaluateAsync(Request(regime), Since(Effective.AddMonths(-30)));
        Assert.Equal(passesAtThirtyMonths, result.Passed);
        Assert.Equal($"{rule.MinTenureMonths} شهراً", Assert.Single(result.Outcomes, o => o.Rule == PromotionEligibilityRules.TenureRule).Required);
    }

    [Fact]
    public async Task A_regime_without_promotion_rules_refuses_on_its_own()
    {
        var result = await EvaluateAsync(Request("no_such_regime"), Since(Effective.AddMonths(-30)));
        Assert.Equal([ServiceRegimePromotionRules.RegimeRulesNotFoundMessage], result.Reasons);
    }

    [Fact]
    public async Task The_vacancy_is_asked_only_where_the_regime_asks_for_it()
    {
        var core = new Mov074HrCore { FreePosition = null };
        var asked = await EvaluateAsync(Request(), Since(Effective.AddMonths(-30)), core);
        Assert.Equal([PromotionEligibilityRules.NoVacancy], asked.Reasons);
        Assert.Equal(1, core.VacancyCalls);

        var notAsked = new HrManagementNoVacancyRule();
        var context = new PromotionEligibilityContext(Request(), notAsked.Rule, new Mov074Facts(new PromotionGradeFact(Effective.AddMonths(-30), true), null));
        var outcome = await new VacancyCheck().CheckAsync(context, CancellationToken.None);
        Assert.True(outcome.Passed);
        Assert.Equal("غير مطلوب", outcome.Required);
    }

    [Fact]
    public async Task The_evaluations_switch_is_off_by_default_and_fails_by_name_when_on()
    {
        var off = await EvaluateAsync(Request(), Since(Effective.AddMonths(-30)));
        Assert.True(Assert.Single(off.Outcomes, o => o.Rule == PromotionEligibilityRules.EvaluationRule).Passed);

        var on = await EvaluateAsync(Request(), Since(Effective.AddMonths(-30)), requireEvaluation: true);
        Assert.Equal([PromotionEligibilityRules.EvaluationNotLinked], on.Reasons);
    }

    [Fact]
    public async Task Several_failures_are_returned_together_and_a_registered_check_joins_them()
    {
        var sanction = new FixedCheck(PromotionCheckOutcome.Fail("عقوبة نافذة", "إنذار", "لا عقوبة نافذة", "PLAN-76", "على الموظف عقوبة نافذة"));
        var result = await EvaluateAsync(Request(), Since(Effective.AddMonths(-12)), new Mov074HrCore { FreePosition = null }, false, sanction);

        Assert.Equal(4, result.Outcomes.Count);
        Assert.Equal(
            ["مدة الإشغال في الدرجة 12 شهراً، وأقل من 24 شهراً التي يطلبها نظام الخدمة law50", PromotionEligibilityRules.NoVacancy, "على الموظف عقوبة نافذة"],
            result.Reasons);
    }

    [Fact]
    public async Task The_approval_refuses_on_every_failed_check_at_once_and_changes_nothing()
    {
        await using var db = new MovementsDbContext(new DbContextOptionsBuilder<MovementsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = Request();
        request.EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow);
        request.RequestedBy = Guid.NewGuid();
        db.PromotionRequests.Add(request);
        await db.SaveChangesAsync();
        var payroll = new Mov074Payroll { Standing = Mov074Payroll.InGrade(request.EmployeeId, since: request.EffectiveDate.AddMonths(-12)) };
        var controller = new PromotionRequestsController(db, Mock.Of<IPublishEndpoint>(), new FakeHrCoreActiveRegimeClient(), Mov072GuardForTests.For(db),
            payroll.Source(), Mov074Eligibility.Evaluator(payroll, new Mov074HrCore { FreePosition = null }), payroll);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrManagementApprover)], "test")),
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());

        await controller.Approve(request.Id);

        var error = Assert.IsType<string>(controller.TempData["Error"]);
        Assert.Contains("12 شهراً", error, StringComparison.Ordinal);
        Assert.Contains(PromotionEligibilityRules.NoVacancy, error, StringComparison.Ordinal);
        Assert.Equal(PromotionRequestStatus.Pending, (await db.PromotionRequests.AsNoTracking().SingleAsync()).Status);
    }

    private sealed class HrManagementNoVacancyRule
    {
        public ServiceRegimePromotionRules.PromotionRule Rule { get; } = new("test_regime", 24, false, "PROMOTION_BONUS", "test");
    }

    private sealed class Mov074Facts(PromotionGradeFact? grade, DateOnly? start) : IPromotionFacts
    {
        public Task<PromotionGradeFact?> GradeAsync(CancellationToken ct) => Task.FromResult(grade);

        public Task<DateOnly?> ServiceStartAsync(CancellationToken ct) => Task.FromResult(start);

        public Task<PromotionVacancyFact?> VacancyAsync(CancellationToken ct) =>
            throw new InvalidOperationException("the vacancy is not asked when the regime does not ask for one");

        public Task<IReadOnlyList<PromotionSanctionFact>?> SanctionsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PromotionSanctionFact>?>([]);
    }

    private sealed class FixedCheck(PromotionCheckOutcome outcome) : IPromotionEligibilityCheck
    {
        public Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct) => Task.FromResult(outcome);
    }
}
