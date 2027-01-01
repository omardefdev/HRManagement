using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Infrastructure.Services.Recruitment;
using HR.Core.Web.Controllers;
using HR.Core.Web.Services;
using HR.Core.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Workflow;
using HRManagement.SharedKernel.Legal;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Payroll.Application.Features.ManualInputs;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using PayrollHarness = HRManagement.UnitTests.Pay054FrameworkHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-9): a code comes from its list. The states of an employment record and of the history, a completed course's row, the type of a
/// manual deduction: what the page offers is what the server takes, and what was stored stays as it was.
/// </summary>
public sealed class Ux085TypedCodeTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private HRCoreDbContext _db = null!;
    private Employee _person = null!;
    private OrgUnit _unit = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        _unit = new OrgUnit { Code = "U85", NameAr = "وحدة" };
        _person = new Employee
        {
            NationalId = "85000000001",
            FirstName = "موظف",
            LastName = "اختبار",
            FullName = "موظف اختبار",
            BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            PrimaryOrgUnitId = _unit.Id
        };
        _db.AddRange(_unit, _person);
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static T With<T>(T controller) where T : Controller
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrCore)],
                "Test", ClaimTypes.Name, ClaimTypes.Role))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private OrgScopeService Scope() => new(_db, new OrgUnitHierarchyCache(new MemoryCache(new MemoryCacheOptions())));

    // ---- An employment record's state ------------------------------------------------------------------------------------------------------

    private EmploymentRecordsController Records() => With(new EmploymentRecordsController(
        _db, Scope(), Mock.Of<IServiceRegimeProvider>(),
        new ServiceRegimeValidator(_db, new RecruitmentLegalSourceValidator(Mock.Of<ILegislationRegisterProvider>())),
        new ServiceRegimeExceptionService(_db)));

    private async Task<EmploymentRecord> RecordAsync(string status)
    {
        var record = new EmploymentRecord
        {
            EmployeeId = _person.Id,
            PositionTitle = "محاسب",
            OrgUnitId = _unit.Id,
            StartDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Status = status
        };
        _db.EmploymentRecords.Add(record);
        await _db.SaveChangesAsync();
        return record;
    }

    private static EmploymentRecordEditViewModel Form(EmploymentRecord record, string status) => new()
    {
        Id = record.Id,
        EmployeeId = record.EmployeeId,
        PositionTitle = record.PositionTitle,
        OrgUnitId = record.OrgUnitId,
        StartDate = record.StartDate,
        EndDate = record.EndDate,
        Status = status
    };

    [Theory]
    [InlineData("active", "ended", "ended", 1)]
    [InlineData("active", "ENDED", "ended", 1)]
    // The same state in the case the code writes is no change of state, and leaves no line in the history.
    [InlineData("Active", "active", "active", 0)]
    // An old word that is none of the three stays while nobody changes it.
    [InlineData("موقوف", "موقوف", "موقوف", 0)]
    [InlineData("موقوف", "closed", "closed", 1)]
    public async Task A_records_state_is_one_of_the_three_or_what_it_already_was(string stored, string posted, string saved, int history)
    {
        var record = await RecordAsync(stored);

        Assert.IsType<RedirectToActionResult>(await Records().Edit(record.Id, Form(record, posted)));

        _db.ChangeTracker.Clear();
        Assert.Equal(saved, (await _db.EmploymentRecords.SingleAsync()).Status);
        Assert.Equal(history, await _db.EmploymentStatusHistories.CountAsync());
    }

    [Fact]
    public async Task Another_word_as_a_records_state_is_refused_by_the_fields_name_and_nothing_is_saved()
    {
        var record = await RecordAsync("active");
        var controller = Records();

        Assert.IsType<ViewResult>(await controller.Edit(record.Id, Form(record, "موقوف")));

        Assert.Equal(EmploymentRecordStatuses.NotInList, Assert.Single(controller.ModelState[nameof(EmploymentRecordEditViewModel.Status)]!.Errors).ErrorMessage);
        _db.ChangeTracker.Clear();
        Assert.Equal("active", (await _db.EmploymentRecords.SingleAsync()).Status);
        Assert.Empty(await _db.EmploymentStatusHistories.ToListAsync());

        controller = Records();
        Assert.IsType<ViewResult>(await controller.Create(new EmploymentRecordCreateViewModel
        {
            EmployeeId = _person.Id,
            PositionTitle = "محاسب",
            OrgUnitId = _unit.Id,
            StartDate = record.StartDate,
            EndDate = record.EndDate,
            Status = "finished"
        }));
        Assert.True(controller.ModelState.ContainsKey(nameof(EmploymentRecordCreateViewModel.Status)));
        Assert.Equal(1, await _db.EmploymentRecords.CountAsync());
    }

    [Fact]
    public void The_lists_of_states_are_in_arabic_whole_and_keep_an_old_word_marked()
    {
        var states = StatusChoices.OfRecord("Active");
        Assert.Equal(EmploymentRecordStatuses.All, states.Select(s => s.Value));
        Assert.Equal("active", Assert.Single(states, s => s.Selected).Value);

        var old = StatusChoices.OfRecord("موقوف");
        Assert.Equal(4, old.Count);
        Assert.Equal(("موقوف", true), (old[^1].Value, old[^1].Selected));
        Assert.Contains("قيمة قديمة", old[^1].Text, StringComparison.Ordinal);

        var history = StatusChoices.OfHistory(null);
        Assert.Equal(history.Count, history.Select(h => h.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(EmploymentRecordStatuses.All, s => Assert.Contains(history, h => string.Equals(h.Value, s, StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(states.Concat(history), s => s.Text.Any(char.IsAsciiLetter));
    }

    [Fact]
    public async Task The_historys_filter_finds_a_state_in_whatever_case_it_was_written()
    {
        foreach (var status in new[] { "active", "Active", "ended" })
            _db.EmploymentStatusHistories.Add(new EmploymentStatusHistory { EmployeeId = _person.Id, NewStatus = status, ChangedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        var controller = With(new StatusHistoryController(_db, Scope()));

        var view = Assert.IsType<ViewResult>(await controller.Index(null, "Active", null, null));

        Assert.Equal(["Active", "active"], Assert.IsAssignableFrom<IEnumerable<EmploymentStatusHistory>>(view.Model).Select(h => h.NewStatus).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_inboxs_filter_compares_the_records_type_and_offers_the_types_it_holds()
    {
        static WorkInboxItem Item(string type) => new() { EntityType = type, Title = $"طلب {type}", CreatedAt = DateTime.UtcNow };
        var items = new[] { Item("LeaveRequest"), Item("TransferRequest"), Item("TransferRequest") };

        var model = new WorkInboxIndexViewModel { Items = items, EntityTypeFilter = "TransferRequest" };

        Assert.Equal(2, model.FilteredItems.Count);
        Assert.Equal(["LeaveRequest", "TransferRequest"], model.EntityTypes.Select(t => t.Value).Order(StringComparer.Ordinal));
        Assert.Equal("TransferRequest", Assert.Single(model.EntityTypes, t => t.Selected).Value);
        Assert.DoesNotContain(model.EntityTypes, t => t.Text.Any(char.IsAsciiLetter));
        // A part of the word is no type.
        Assert.Empty(new WorkInboxIndexViewModel { Items = items, EntityTypeFilter = "Transfer" }.FilteredItems);
    }

    // ---- A course's row --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_a_courses_row_never_changes_the_courses_id_and_the_page_shows_no_id()
    {
        var course = Guid.NewGuid().ToString("D");
        var row = new Qualification { EmployeeId = _person.Id, QualificationCode = course, Title = "دورة السلامة" };
        _db.Qualifications.Add(row);
        await _db.SaveChangesAsync();
        QualificationsController Controller() => With(new QualificationsController(
            _db, Mock.Of<IEmployeeDetailsViewBuilder>(), Mock.Of<IFileReferenceClient>(), Scope()));

        var form = Assert.IsType<QualificationEditViewModel>(Assert.IsType<ViewResult>(await Controller().Edit(row.Id)).Model);
        Assert.True(form.FromCourse);

        // The form shows no code, so none comes back: the training's second delivery still finds its row.
        (form.QualificationCode, form.Title, form.FromCourse) = (null, "دورة السلامة المهنية", false);
        Assert.IsType<RedirectToActionResult>(await Controller().Edit(row.Id, form));

        _db.ChangeTracker.Clear();
        var saved = await _db.Qualifications.SingleAsync();
        Assert.Equal((course, "دورة السلامة المهنية"), (saved.QualificationCode, saved.Title));
        Assert.Equal(QualificationCodeText.Course, QualificationCodeText.Of(saved.QualificationCode, new Dictionary<string, string>()));
        Assert.Equal("إجازة جامعية (UNI)", QualificationCodeText.Of("UNI", new Dictionary<string, string> { ["UNI"] = "إجازة جامعية" }));
        Assert.Equal("قيمة قديمة (OLD)", QualificationCodeText.Of("OLD", new Dictionary<string, string> { ["UNI"] = "إجازة جامعية" }));
    }

    // ---- A manual deduction's type ---------------------------------------------------------------------------------------------------------

    private static readonly DeductionType[] Types =
    [
        new() { Code = "FINE", NameAr = "غرامة تأخير" },
        new() { Code = "INS", NameAr = "تأمينات اجتماعية", IsStatutory = true },
        // A type under one of the system's words: never offered, whatever it is called.
        new() { Code = "REC", NameAr = "correctionrecovery" },
        // Nor one that reads like the system's own in every list.
        new() { Code = "ADV", NameAr = "استرداد سلفة" },
    ];

    [Fact]
    public void The_types_offered_are_the_agencys_own_that_are_not_statutory_and_another_deduction()
    {
        Assert.Equal(["غرامة تأخير", DeductionTypeChoices.Other], DeductionTypeChoices.Offered(Types));

        var filter = DeductionTypeChoices.ForFilter(Types);
        // An old row holds the type's code: the filter by the type's name finds it.
        Assert.Equal(["غرامة تأخير", "FINE"], filter.Single(c => c.NameAr == "غرامة تأخير").Stored);
        Assert.All(DeductionTypeChoices.System.Keys, word => Assert.Contains(filter, c => c.Value == word && !c.NameAr.Any(char.IsAsciiLetter)));
        Assert.Equal("غرامة تأخير", DeductionTypeChoices.NameOf("FINE", Types));
        Assert.Equal("نصّ قديم", DeductionTypeChoices.NameOf("نصّ قديم", Types));
    }

    [Theory]
    [InlineData("غرامة تأخير", true)]
    [InlineData(" غرامة تأخير ", true)]
    [InlineData(DeductionTypeChoices.Other, true)]
    [InlineData("تأمينات اجتماعية", false)]
    [InlineData("FINE", false)]
    [InlineData("نصّ حر", false)]
    [InlineData("AdvanceRecovery", false)]
    [InlineData("advancefinalrecovery", false)]
    [InlineData("CORRECTIONRECOVERY", false)]
    [InlineData("DisciplinaryDeduction", false)]
    [InlineData("UnpaidLeave", false)]
    public async Task The_handler_takes_a_type_of_the_list_only_and_never_a_word_of_the_systems(string posted, bool accepted)
    {
        using var h = new PayrollHarness();
        await using var db = h.Db();
        var employee = Guid.NewGuid();
        db.AddRange(Types.Select(t => new DeductionType { Code = t.Code, NameAr = t.NameAr, IsStatutory = t.IsStatutory }));
        db.EmployeePayProfiles.Add(new EmployeePayProfile { EmployeeId = employee, BaseSalary = 100_000m, IsActive = true, EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
        await db.SaveChangesAsync();

        var result = await new CreateManualInputHandler(h.Repository(db), Microsoft.Extensions.Options.Options.Create(new PayrollManualInputOptions())).Handle(
            new CreateManualInputCommand(ManualInputKind.Deduction, employee, 250m, "قرار", PayrollHarness.Editor, DeductionType: posted), CancellationToken.None);

        Assert.Equal(accepted, result.Success);
        if (accepted)
            // The name is what is stored: the payslip prints it.
            Assert.Equal(posted.Trim(), (await db.DeductionRecords.SingleAsync()).DeductionType);
        else
            Assert.Equal((ManualInputMessages.DeductionTypeNotOffered, 0), (result.Error, await db.DeductionRecords.CountAsync()));
    }
}
