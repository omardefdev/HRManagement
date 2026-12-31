using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Infrastructure.Services.Recruitment;
using HR.Core.Web.Controllers;
using HR.Core.Web.ViewModels;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Repositories;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;
using ValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-82 (P-10): a service regime is proposed by one person and decided by another; the exception stays open until the decision; the forms give
/// nobody a new regime alone; and the decision reaches the pay profile.
/// </summary>
public sealed class Ops082RegimeClassificationTests
{
    private static readonly DateTime Hired = new(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Proposer = Guid.NewGuid();
    private static readonly Guid Approver = Guid.NewGuid();

    private sealed record Core(HRCoreDbContext Db, ServiceRegimeRequests Requests, ServiceRegimeExceptionService Exceptions, ServiceRegimeValidator Regimes, Mock<IPublishEndpoint> Bus)
    {
        public async Task<EmployeeRegimeClassificationRequest> PendingAsync(Employee employee) =>
            await Db.EmployeeRegimeClassificationRequests.SingleAsync(r => r.EmployeeId == employee.Id && r.Status == RegimeRequestStatus.Pending);
    }

    private static async Task<Core> StartAsync()
    {
        var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await LegislationRegisterSeeder.SeedAsync(db);
        var legislation = new LegislationRegisterProvider(db);
        await ServiceRegimeSeeder.SeedAsync(db, legislation);
        var regimes = new ServiceRegimeValidator(db, new RecruitmentLegalSourceValidator(legislation));
        var bus = new Mock<IPublishEndpoint>();
        return new Core(db, new ServiceRegimeRequests(db, new ServiceRegimeTransitionService(db, regimes), regimes, bus.Object), new ServiceRegimeExceptionService(db), regimes, bus);
    }

    private static async Task<(Employee Employee, EmploymentRecord Record)> EmployeeAsync(Core core, string? regime, string name = "سامر الأحمد")
    {
        var employee = new Employee
        {
            NationalId = Guid.NewGuid().ToString("N")[..10],
            FirstName = "سامر",
            LastName = "الأحمد",
            FullName = name,
            BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Gender = Gender.Male,
            HireDate = Hired,
            CurrentStatus = EmploymentStatus.Active
        };
        var record = new EmploymentRecord { Employee = employee, PositionTitle = "محاسب", StartDate = Hired, LegalRegimeId = regime };
        core.Db.AddRange(employee, record);
        await core.Db.SaveChangesAsync();
        await core.Exceptions.EnqueueIfUnclassifiedAsync(employee, record, ServiceRegimeExceptionSource.Hire, null);
        return (employee, record);
    }

    private static RegimeProposal To(string? regime, string? condition = null, DateOnly? from = null, string? reference = "قرار 12/2026", string? reason = "تصنيف") =>
        new(regime, condition, reference, from, reason);

    [Fact]
    public void Every_condition_of_the_pack_has_an_Arabic_name()
    {
        var conditions = ServiceRegimeTransitionRules.GetAllowedTransitions().Select(t => t.Condition).Distinct().ToList();
        Assert.NotEmpty(conditions);
        Assert.All(conditions, c => Assert.Contains(ServiceRegimeTransitionRules.ConditionName(c), ch => ch is >= 'ء' and <= 'ي'));
    }

    [Fact]
    public async Task One_proposes_for_several_and_nothing_changes_until_another_approves()
    {
        var core = await StartAsync();
        var (first, firstRecord) = await EmployeeAsync(core, null);
        var (second, _) = await EmployeeAsync(core, null, "رنا خليل");

        Assert.Null(await core.Requests.ProposeAsync([first.Id, second.Id], To("law50"), Proposer, default));

        Assert.All(await core.Db.ServiceRegimeExceptions.ToListAsync(), e => Assert.Equal(ServiceRegimeExceptionStatus.Open, e.Status));
        Assert.True((await new ServiceRegimePayrollBlockService(core.Db).GetBlockersAsync([first.Id])).Single().Blocked);
        Assert.Null(firstRecord.LegalRegimeId);

        var request = await core.PendingAsync(first);
        Assert.Equal(ServiceRegimeRequests.OwnRequestMessage, await core.Requests.DecideAsync(request.Id, true, null, Proposer, default));
        Assert.Equal(ServiceRegimeRequests.NobodyMessage, await core.Requests.DecideAsync(request.Id, true, null, null, default));
        core.Bus.VerifyNoOtherCalls();

        Assert.Null(await core.Requests.DecideAsync(request.Id, true, null, Approver, default));

        Assert.Equal("law50", firstRecord.LegalRegimeId);
        var history = await core.Db.EmploymentRegimeTransitions.SingleAsync();
        Assert.Equal(((string?)null, "law50", Hired, "قرار 12/2026", (Guid?)Approver),
            (history.FromRegimeId, history.ToRegimeId, history.EffectiveFrom, history.TransitionDecisionRef, history.AppliedBy));
        Assert.False((await new ServiceRegimePayrollBlockService(core.Db).GetBlockersAsync([first.Id])).Single().Blocked);
        Assert.True((await new ServiceRegimePayrollBlockService(core.Db).GetBlockersAsync([second.Id])).Single().Blocked);
        Assert.Single(core.Bus.Invocations, i => i.Method.IsGenericMethod && i.Method.GetGenericArguments()[0] == typeof(IEmployeeServiceRegimeSet));

        // Decided once: a second decision finds nothing.
        Assert.Equal(ServiceRegimeRequests.NoRequestMessage, await core.Requests.DecideAsync(request.Id, false, "سبب", Approver, default));
    }

    [Fact]
    public async Task A_return_needs_its_reason_and_leaves_the_employee_as_he_was()
    {
        var core = await StartAsync();
        var (employee, record) = await EmployeeAsync(core, null);
        Assert.Null(await core.Requests.ProposeAsync([employee.Id], To("law53"), Proposer, default));
        var request = await core.PendingAsync(employee);

        Assert.Equal(ServiceRegimeRequests.NoteRequiredMessage, await core.Requests.DecideAsync(request.Id, false, " ", Approver, default));
        Assert.Null(await core.Requests.DecideAsync(request.Id, false, "القرار لغيره", Approver, default));

        Assert.Equal((RegimeRequestStatus.Returned, "القرار لغيره"), (request.Status, request.DecisionNote));
        Assert.Null(record.LegalRegimeId);
        Assert.Equal(ServiceRegimeExceptionStatus.Open, (await core.Db.ServiceRegimeExceptions.SingleAsync()).Status);
        Assert.Empty(core.Bus.Invocations);
        // He can be proposed again.
        Assert.Null(await core.Requests.ProposeAsync([employee.Id], To("law50"), Proposer, default));
    }

    [Fact]
    public async Task A_proposal_is_refused_with_its_reason_and_one_refused_employee_refuses_them_all()
    {
        var core = await StartAsync();
        var (employee, _) = await EmployeeAsync(core, null);
        var (other, _) = await EmployeeAsync(core, "law50", "رنا خليل");
        async Task<string?> ProposeAsync(RegimeProposal proposal, params Guid[] ids) => await core.Requests.ProposeAsync(ids, proposal, Proposer, default);

        Assert.Equal(ServiceRegimeRequests.NobodyMessage, await core.Requests.ProposeAsync([employee.Id], To("law50"), null, default));
        Assert.Equal(ServiceRegimeRequests.NoEmployeeMessage, await ProposeAsync(To("law50")));
        Assert.Equal(ServiceRegimeRequests.RegimeRequiredMessage, await ProposeAsync(To(null), employee.Id));
        Assert.Equal(ServiceRegimeTransitionRules.DecisionRefRequiredMessage, await ProposeAsync(To("law50", reference: " "), employee.Id));
        Assert.Equal(ServiceRegimeRequests.ReasonRequiredMessage, await ProposeAsync(To("law50", reason: null), employee.Id));
        Assert.Equal(ServiceRegimeRules.NotFoundMessage, await ProposeAsync(To("nothing"), employee.Id));
        Assert.Contains(ServiceRegimeRequests.FutureDateMessage, await ProposeAsync(To("law50", from: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2)), employee.Id));
        Assert.Contains(ServiceRegimeRequests.BeforeRecordMessage, await ProposeAsync(To("law50", from: new DateOnly(2024, 2, 29)), employee.Id));

        var refusal = await ProposeAsync(To("law50"), employee.Id, other.Id);
        Assert.Equal($"رنا خليل: {ServiceRegimeTransitionRules.SameRegimeMessage}", refusal);
        core.Db.ChangeTracker.Clear();
        Assert.Empty(await core.Db.EmployeeRegimeClassificationRequests.ToListAsync());

        Assert.Null(await ProposeAsync(To("law50"), employee.Id));
        Assert.Contains(ServiceRegimeRequests.AlreadyAskedMessage, await ProposeAsync(To("law53"), employee.Id));
    }

    [Fact]
    public async Task A_change_takes_an_allowed_transition_its_condition_and_its_date_and_opens_no_exception()
    {
        var core = await StartAsync();
        var (employee, record) = await EmployeeAsync(core, "law50");
        var from = new DateOnly(2026, 6, 1);
        async Task<string?> ProposeAsync(RegimeProposal proposal) => await core.Requests.ProposeAsync([employee.Id], proposal, Proposer, default);

        Assert.Contains(ServiceRegimeRequests.ConditionRequiredMessage, await ProposeAsync(To("law53", from: from)));
        Assert.Contains(ServiceRegimeRequests.ConditionRequiredMessage, await ProposeAsync(To("law53", "transfer_to_bank", from)));
        Assert.Contains(ServiceRegimeRequests.DateRequiredMessage, await ProposeAsync(To("law53", "agency_reclassification")));
        Assert.Null(await ProposeAsync(To("law53", "agency_reclassification", from)));
        Assert.Empty(await core.Db.ServiceRegimeExceptions.ToListAsync());

        // His record was changed by another way (a transfer) while the request waited: it cannot be approved, only returned.
        record.LegalRegimeId = "special_banking";
        await core.Db.SaveChangesAsync();
        var request = await core.PendingAsync(employee);
        Assert.Equal(ServiceRegimeRequests.RecordChangedMessage, await core.Requests.DecideAsync(request.Id, true, null, Approver, default));
        record.LegalRegimeId = "law50";
        await core.Db.SaveChangesAsync();

        Assert.Null(await core.Requests.DecideAsync(request.Id, true, null, Approver, default));
        Assert.Equal("law53", record.LegalRegimeId);
        var history = await core.Db.EmploymentRegimeTransitions.SingleAsync();
        Assert.Equal(("law50", "agency_reclassification", from), (history.FromRegimeId, history.ConditionCode, DateOnly.FromDateTime(history.EffectiveFrom)));
    }

    [Fact]
    public async Task The_exception_stays_open_while_another_open_record_has_no_regime()
    {
        var core = await StartAsync();
        var (employee, _) = await EmployeeAsync(core, null);
        var second = new EmploymentRecord { EmployeeId = employee.Id, PositionTitle = "أمين صندوق", StartDate = Hired.AddYears(1) };
        core.Db.Add(second);
        await core.Db.SaveChangesAsync();

        foreach (var expected in new[] { ServiceRegimeExceptionStatus.Open, ServiceRegimeExceptionStatus.Resolved })
        {
            Assert.Null(await core.Requests.ProposeAsync([employee.Id], To("law50"), Proposer, default));
            Assert.Null(await core.Requests.DecideAsync((await core.PendingAsync(employee)).Id, true, null, Approver, default));
            Assert.Equal(expected, (await core.Db.ServiceRegimeExceptions.SingleAsync()).Status);
        }

        Assert.All(await core.Db.EmploymentRecords.ToListAsync(), r => Assert.Equal("law50", r.LegalRegimeId));
    }

    [Fact]
    public async Task An_unclassified_employee_cannot_be_taken_off_the_list_by_hand()
    {
        var core = await StartAsync();
        var (_, record) = await EmployeeAsync(core, null);
        var exception = await core.Db.ServiceRegimeExceptions.SingleAsync();

        Assert.Equal(ServiceRegimeExceptionRules.StillUnclassifiedMessage, await core.Exceptions.DismissAsync(exception.Id, "لا حاجة", Proposer));
        Assert.Equal(ServiceRegimeExceptionStatus.Open, exception.Status);

        record.EndDate = DateTime.UtcNow;
        await core.Db.SaveChangesAsync();
        Assert.Null(await core.Exceptions.DismissAsync(exception.Id, "انتهى سجله", Proposer));
        Assert.Equal(ServiceRegimeExceptionStatus.Dismissed, exception.Status);
    }

    [Fact]
    public async Task The_decision_of_article_159_changes_no_regime()
    {
        var core = await StartAsync();
        var (employee, record) = await EmployeeAsync(core, "law50");
        var conflict = (await core.Exceptions.EnqueueArticle159Async(
            employee.Id, record.Id, "law50", "special_banking", "{}", ServiceRegimeExceptionSource.Transition))!;

        Assert.Null(await core.Exceptions.ResolveArticle159Async(conflict.Id, "SYR-DEC-159", "رُوجع التعارض", Proposer, "ملاحظة"));

        Assert.Equal((ServiceRegimeExceptionStatus.Resolved, "SYR-DEC-159", (string?)null), (conflict.Status, conflict.LegalDecisionId, conflict.ResolvedRegimeId));
        Assert.Equal("law50", record.LegalRegimeId);
        Assert.Empty(await core.Db.EmploymentRegimeTransitions.ToListAsync());
    }

    // ---- The forms ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_employee_is_not_accepted_without_a_regime()
    {
        var results = new List<ValidationResult>();
        var form = new EmployeeCreateViewModel { NationalId = "1", FirstName = "سامر", LastName = "الأحمد", BirthDate = Hired };
        Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);
        Assert.Equal([nameof(EmployeeCreateViewModel.LegalRegimeId)], results.SelectMany(r => r.MemberNames));
    }

    private static EmploymentRecordsController Records(Core core)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Proposer.ToString("D")), new Claim(ClaimTypes.Role, "hr-core")], "Test", ClaimTypes.Name, ClaimTypes.Role))
        };
        return new EmploymentRecordsController(
            core.Db, new OrgScopeService(core.Db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions()))), Mock.Of<IServiceRegimeProvider>(), core.Regimes, core.Exceptions)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>())
        };
    }

    [Fact]
    public async Task The_records_form_offers_the_present_regime_and_gives_nobody_another_one()
    {
        var core = await StartAsync();
        var (employee, _) = await EmployeeAsync(core, "law50");
        var controller = Records(core);

        var form = Assert.IsType<EmploymentRecordCreateViewModel>(Assert.IsType<ViewResult>(await controller.Create(employee.Id)).Model);
        Assert.Equal("law50", form.LegalRegimeId);
        Assert.Contains(form.LegalRegimes, r => r.Value == "law53");

        (form.PositionTitle, form.LegalRegimeId) = ("محاسب أول", "law53");
        Assert.IsType<ViewResult>(await controller.Create(form));
        Assert.True(controller.ModelState.ContainsKey(nameof(form.LegalRegimeId)));
        Assert.Single(await core.Db.EmploymentRecords.ToListAsync());

        controller = Records(core);
        form.LegalRegimeId = "law50";
        Assert.IsType<RedirectToActionResult>(await controller.Create(form));
        Assert.Equal(2, await core.Db.EmploymentRecords.CountAsync(r => r.LegalRegimeId == "law50"));
        Assert.Empty(await core.Db.ServiceRegimeExceptions.ToListAsync());

        // A closed record tells what was: any regime.
        controller = Records(core);
        (form.LegalRegimeId, form.EndDate) = ("law53", Hired);
        Assert.IsType<RedirectToActionResult>(await controller.Create(form));
        Assert.Empty(await core.Db.ServiceRegimeExceptions.ToListAsync());
    }

    [Fact]
    public async Task A_closed_record_is_not_opened_again_to_give_a_regime_without_a_second_person()
    {
        var core = await StartAsync();
        var (employee, present) = await EmployeeAsync(core, "law50");
        EmploymentRecord Closed(string regime) => new() { EmployeeId = employee.Id, PositionTitle = "محاسب", StartDate = Hired, EndDate = Hired.AddMonths(6), LegalRegimeId = regime };
        var (other, same) = (Closed("law53"), Closed("law50"));
        core.Db.AddRange(other, same);
        await core.Db.SaveChangesAsync();

        async Task<IActionResult> OpenAsync(EmploymentRecord record, EmploymentRecordsController controller)
        {
            var form = Assert.IsType<EmploymentRecordEditViewModel>(Assert.IsType<ViewResult>(await controller.Edit(record.Id)).Model);
            form.EndDate = null;
            return await controller.Edit(record.Id, form);
        }

        var refused = Records(core);
        Assert.IsType<ViewResult>(await OpenAsync(other, refused));
        Assert.True(refused.ModelState.ContainsKey(nameof(EmploymentRecordEditViewModel.EndDate)));
        Assert.NotNull((await core.Db.EmploymentRecords.AsNoTracking().SingleAsync(r => r.Id == other.Id)).EndDate);

        Assert.IsType<RedirectToActionResult>(await OpenAsync(same, Records(core)));

        // Nor once the present record is closed: he has no regime then, and one person gives him none.
        foreach (var open in await core.Db.EmploymentRecords.Where(r => r.EndDate == null).ToListAsync())
            open.EndDate = Hired.AddYears(1);
        await core.Db.SaveChangesAsync();
        Assert.IsType<ViewResult>(await OpenAsync(other, Records(core)));
        Assert.IsType<ViewResult>(await OpenAsync(present, Records(core)));
        Assert.Empty(await core.Db.EmploymentRecords.AsNoTracking().Where(r => r.EndDate == null).ToListAsync());
    }

    [Fact]
    public async Task An_open_record_not_classified_yet_opens_its_exception_at_once_and_the_page_says_so()
    {
        var core = await StartAsync();
        var (employee, _) = await EmployeeAsync(core, "law50");
        var controller = Records(core);

        Assert.IsType<RedirectToActionResult>(await controller.Create(new EmploymentRecordCreateViewModel { EmployeeId = employee.Id, PositionTitle = "محاسب أول" }));

        Assert.Equal(ServiceRegimeExceptionStatus.Open, (await core.Db.ServiceRegimeExceptions.SingleAsync()).Status);
        Assert.Contains("يتوقف مسير رواتب الجهة", Assert.IsType<string>(controller.TempData["Warning"]));
    }

    // ---- Payroll ------------------------------------------------------------------------------------------------------------------------

    private static async Task HearAsync(H h, Guid employee, string? code, DateOnly from)
    {
        await using var db = h.Db();
        await new HandleEmployeeServiceRegimeSetHandler(new PayrollRepository(db), h.Applier(db), h.Calendar)
            .Handle(new HandleEmployeeServiceRegimeSetCommand(employee, code, from, "قرار 12/2026"), default);
    }

    private static async Task<List<EmployeePayProfile>> ProfilesAsync(H h, Guid employee)
    {
        await using var db = h.Db();
        return await db.EmployeePayProfiles.AsNoTracking().Where(p => p.EmployeeId == employee).OrderBy(p => p.EffectiveFrom).ThenBy(p => p.IsActive).ToListAsync();
    }

    [Fact]
    public async Task Payroll_fills_a_missing_code_and_corrects_a_profile_that_was_never_in_force()
    {
        var h = await new H().SeedAsync();
        var from = new DateOnly(2026, 6, 1);

        await HearAsync(h, H.OtherEmployee, "LAW_50_2004", from);
        var made = Assert.Single(await ProfilesAsync(h, H.OtherEmployee));
        Assert.Equal(("LAW_50_2004", false, 0m), (made.RegimeCode, made.IsActive, made.BaseSalary));

        await HearAsync(h, H.OtherEmployee, "LAW_53_2021", from);
        Assert.Equal((made.Id, "LAW_53_2021"), Assert.Single((await ProfilesAsync(h, H.OtherEmployee)).Select(p => (p.Id, p.RegimeCode))));

        await using (var db = h.Db())
        {
            (await db.EmployeePayProfiles.SingleAsync(p => p.EmployeeId == H.Employee)).RegimeCode = null;
            await db.SaveChangesAsync();
        }

        await HearAsync(h, H.Employee, "LAW_50_2004", from);
        Assert.Equal((h.ProfileId, "LAW_50_2004", true), Assert.Single((await ProfilesAsync(h, H.Employee)).Select(p => (p.Id, p.RegimeCode, p.IsActive))));
        Assert.Empty(h.Events.Published);
    }

    [Theory]
    [InlineData("2026-06-01", "2026-06-01")]
    [InlineData("2025-06-01", "2026-01-01")] // the version in force starts later than the decision
    public async Task Another_code_over_a_profile_in_force_is_a_new_version_with_the_decision_named(string decided, string expected)
    {
        var h = await new H().SeedAsync();

        await HearAsync(h, H.Employee, "LAW_53_2021", DateOnly.Parse(decided, System.Globalization.CultureInfo.InvariantCulture));
        // The message again changes nothing.
        await HearAsync(h, H.Employee, "LAW_53_2021", DateOnly.Parse(decided, System.Globalization.CultureInfo.InvariantCulture));

        var profiles = await ProfilesAsync(h, H.Employee);
        Assert.Equal(2, profiles.Count);
        var now = Assert.Single(profiles, p => p.IsActive);
        Assert.Equal(("LAW_53_2021", H.Salary, (Guid?)H.Unit, expected),
            (now.RegimeCode, now.BaseSalary, now.OrgUnitId, now.EffectiveFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        await using var db = h.Db();
        var change = await db.PayProfileChangeRequests.SingleAsync();
        Assert.Equal((PayProfileChangeKind.Placement, PayProfileChangeSource.Correction, "قرار 12/2026"), (change.ChangeKind, change.Source, change.SourceReference));
    }

    [Fact]
    public async Task A_regime_payroll_has_no_rules_for_empties_the_code_and_a_refusal_is_never_silent()
    {
        var h = await new H().SeedAsync();
        await HearAsync(h, H.Employee, null, new DateOnly(2026, 6, 1));
        Assert.Null(Assert.Single(await ProfilesAsync(h, H.Employee), p => p.IsActive).RegimeCode);

        // His service ended: no profile is in force, and another code cannot be applied. It is said, not swallowed.
        await using (var db = h.Db())
        {
            db.Add(new EmployeePayProfile
            {
                EmployeeId = H.OtherEmployee,
                RegimeCode = "LAW_50_2004",
                EffectiveFrom = Hired,
                EffectiveTo = Hired.AddYears(1),
                IsActive = false
            });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => HearAsync(h, H.OtherEmployee, "LAW_53_2021", new DateOnly(2026, 6, 1)));
    }
}
