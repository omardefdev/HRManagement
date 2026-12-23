using System.Text.Json;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Consumers;
using HR.Core.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Enums;
using MassTransit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§2, P-6, G-SEP-10): only the separation journey's completion ends a service. Every source against every target status; the
/// override bends the transition table, never the source rule; the correction refuses a terminal status at its creation and at its
/// approval; HR.Core's medical consumers set no terminal status, and a single recommendation none at all (D-TBH-1); death maps to
/// <c>Deceased</c>.
/// </summary>
public sealed class Sep061StatusSourceTests
{
    private static Employee NewEmployee(EmploymentStatus status = EmploymentStatus.Active) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.Parse("00000000-0000-4000-8000-000000000001"),
        NationalId = "N" + Guid.NewGuid().ToString("N")[..10],
        FirstName = "سامي",
        LastName = "الحلبي",
        FullName = "سامي الحلبي",
        BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        Gender = Gender.Male,
        CurrentStatus = status,
        HireDate = new DateTime(2015, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    public static TheoryData<StatusChangeSource, EmploymentStatus> EverySourceAndTarget()
    {
        var data = new TheoryData<StatusChangeSource, EmploymentStatus>();
        foreach (var source in Enum.GetValues<StatusChangeSource>())
            foreach (var target in Enum.GetValues<EmploymentStatus>())
                data.Add(source, target);
        return data;
    }

    [Theory]
    [MemberData(nameof(EverySourceAndTarget))]
    public void A_terminal_status_comes_only_from_its_own_source(StatusChangeSource source, EmploymentStatus target)
    {
        var serviceEnding = target is EmploymentStatus.Terminated or EmploymentStatus.Retired or EmploymentStatus.Resigned or EmploymentStatus.Deceased;
        var legal = target is EmploymentStatus.Anonymized or EmploymentStatus.Merged;
        var expected = serviceEnding ? source == StatusChangeSource.SeparationCompleted
            : legal ? source == StatusChangeSource.LegalLifecycle
            : true;
        Assert.Equal(expected, EmployeeLifecycleService.SourceAllows(source, target));

        // Through the service, from a status the table lets reach the target (the override, so the table is not what is judged).
        var start = target == EmploymentStatus.Active ? EmploymentStatus.OnLeave : EmploymentStatus.Active;
        var employee = NewEmployee(start);
        var history = new List<EmploymentStatusHistory>();
        var (ok, error) = EmployeeLifecycleService.TryChangeStatus(employee, target, "اختبار", null, history, source, allowAdminOverride: true);
        if (source == StatusChangeSource.Rehire && expected)
        {
            // PLAN-63 (§4): the premise flipped for Rehire, unused until then — it is the one way out of a terminal status
            // (Terminated, Resigned, Retired → PendingActivation, Sep063RehireRulesTests) and does nothing else.
            Assert.Equal((false, EmployeeLifecycleService.RehireRefusedMessage(start)), (ok, error));
            Assert.Equal(start, employee.CurrentStatus);
            Assert.Empty(history);
            return;
        }

        if (expected)
        {
            Assert.True(ok, error);
            Assert.Equal(target, employee.CurrentStatus);
        }
        else
        {
            Assert.Equal((false, EmployeeLifecycleService.TerminalSourceMessage), (ok, error));
            Assert.Equal(start, employee.CurrentStatus);
            Assert.Empty(history);
        }
    }

    [Fact]
    public void The_source_rule_is_judged_before_the_transition_table_and_the_override_does_not_lift_it()
    {
        var employee = NewEmployee();
        var history = new List<EmploymentStatusHistory>();
        Assert.Equal((false, EmployeeLifecycleService.TerminalSourceMessage),
            EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Terminated, "تعديل", null, history, StatusChangeSource.ManualEdit));
        Assert.Equal((false, EmployeeLifecycleService.TerminalSourceMessage),
            EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Retired, "تصحيح", null, history, StatusChangeSource.Correction, allowAdminOverride: true));
        Assert.Equal((false, EmployeeLifecycleService.TerminalSourceMessage),
            EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Retired, "طبي", null, history, StatusChangeSource.Medical));
        Assert.Equal(EmploymentStatus.Active, employee.CurrentStatus);

        // The transition table still applies to the journey's own source (rule 3: its transitions are unchanged).
        var ended = NewEmployee(EmploymentStatus.Terminated);
        Assert.False(EmployeeLifecycleService.TryChangeStatus(ended, EmploymentStatus.Resigned, "x", null, history, StatusChangeSource.SeparationCompleted).Success);
        Assert.True(EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Deceased, "وفاة", null, history, StatusChangeSource.SeparationCompleted).Success);
        Assert.DoesNotContain(history, h => h.NewStatus != nameof(EmploymentStatus.Deceased));
    }

    [Theory]
    [InlineData("Death", EmploymentStatus.Deceased)]
    [InlineData("death", EmploymentStatus.Deceased)]
    [InlineData("Resignation", EmploymentStatus.Resigned)]
    [InlineData("Retirement", EmploymentStatus.Retired)]
    [InlineData("Medical", EmploymentStatus.Terminated)]
    public void Death_maps_to_Deceased(string separationType, EmploymentStatus expected) =>
        Assert.Equal(expected, EmploymentStatusRules.MapSeparationType(separationType));

    // ── The correction.

    private static IReadOnlyDictionary<string, JsonElement> Changes(object status) =>
        new Dictionary<string, JsonElement> { ["CurrentStatus"] = JsonSerializer.SerializeToElement(status) };

    [Theory]
    [InlineData("Terminated")]
    [InlineData("retired")]
    [InlineData("Deceased")]
    [InlineData("Anonymized")]
    [InlineData(2)]
    public void A_correction_asking_for_a_terminal_status_is_refused_at_its_creation(object status)
    {
        var (correction, error) = EmployeeCorrectionService.CreateRequest(NewEmployee(), Changes(status), "سبب التصحيح", Guid.NewGuid());
        Assert.Null(correction);
        Assert.Equal(EmployeeLifecycleService.TerminalSourceMessage, error);

        var (allowed, none) = EmployeeCorrectionService.CreateRequest(NewEmployee(), Changes("Suspended"), "سبب التصحيح", Guid.NewGuid());
        Assert.NotNull(allowed);
        Assert.Null(none);
    }

    [Fact]
    public void A_correction_pending_from_before_this_release_is_refused_at_its_approval()
    {
        var employee = NewEmployee();
        var pending = new EmployeeCorrection
        {
            EmployeeId = employee.Id,
            Reason = "تصحيح قديم",
            ChangesJson = """{"before":{"CurrentStatus":"Active"},"after":{"CurrentStatus":"Retired"}}""",
            Status = ApprovalStatus.Pending
        };
        var history = new List<EmploymentStatusHistory>();

        var (ok, error) = EmployeeCorrectionService.ApplyApproved(employee, pending, Guid.NewGuid(), history);

        Assert.Equal((false, EmployeeLifecycleService.TerminalSourceMessage), (ok, error));
        Assert.Equal(EmploymentStatus.Active, employee.CurrentStatus);
        Assert.Empty(history);
    }

    // ── HR.Core's medical consumers.

    private sealed class Db : IAsyncDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");
        public HRCoreDbContext Context { get; }

        public Db()
        {
            _connection.Open();
            Context = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options);
            Context.Database.EnsureCreated();
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.SetupGet(c => c.MessageId).Returns(NewId.NextGuid());
        return context.Object;
    }

    private static IMedicalDecisionIssued Decision(Guid employee, string medicalRef) => Mock.Of<IMedicalDecisionIssued>(m =>
        m.EmployeeId == employee && m.MedicalRef == medicalRef && m.EffectiveDate == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        && m.SourceSystem == "HR.Health" && m.CorrelationId == Guid.NewGuid().ToString() && m.SchemaVersion == 1 && m.Notes == null);

    private static IMedicalRecommendationIssued Recommendation(Guid employee, string type) => Mock.Of<IMedicalRecommendationIssued>(m =>
        m.EmployeeId == employee && m.RecommendationType == type && m.Details == "تقرير الطبيب" && m.RecommendationId == Guid.NewGuid()
        && m.IssuedAt == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) && m.SchemaVersion == 2);

    [Fact]
    public async Task A_committees_retirement_sets_no_status_and_records_that_it_waits_for_the_journey()
    {
        await using var db = new Db();
        var employee = NewEmployee();
        db.Context.Employees.Add(employee);
        await db.Context.SaveChangesAsync();

        await new MedicalDecisionIssuedConsumer(db.Context, NullLogger<MedicalDecisionIssuedConsumer>.Instance)
            .Consume(Context(Decision(employee.Id, "MEDICAL_RETIREMENT")));

        db.Context.ChangeTracker.Clear();
        Assert.Equal(EmploymentStatus.Active, (await db.Context.Employees.SingleAsync(e => e.Id == employee.Id)).CurrentStatus);
        var row = await db.Context.EmploymentStatusHistories.SingleAsync(h => h.EmployeeId == employee.Id);
        Assert.Equal(("Active", "Active"), (row.OldStatus, row.NewStatus));
        Assert.Contains(MedicalEmploymentEffectRules.CommitteeRetirementNote, row.Reason);
    }

    /// <summary>
    /// PLAN-78 (P-8, D-TBH-1): a committee's return to work sets no status (that branch was never reached: it was not published), and its
    /// limited duties, desk work and compensation write no employment record — HR.Movements and Payroll open their requests. One history
    /// row each, with its Arabic line and no text from the message.
    /// </summary>
    [Theory]
    [InlineData("RETURN_TO_WORK", MedicalEmploymentEffectRules.ReturnToWorkNote)]
    [InlineData("LIMITED_DUTIES", MedicalEmploymentEffectRules.LimitedDutiesNote)]
    [InlineData("DESK_WORK", MedicalEmploymentEffectRules.DeskWorkNote)]
    [InlineData("COMPENSATION", MedicalEmploymentEffectRules.CompensationNote)]
    public async Task A_committees_decision_sets_no_status_and_writes_no_employment_record(string medicalRef, string line)
    {
        await using var db = new Db();
        var away = NewEmployee(EmploymentStatus.Suspended);
        db.Context.Employees.Add(away);
        await db.Context.SaveChangesAsync();
        var records = await db.Context.EmploymentRecords.CountAsync(r => r.EmployeeId == away.Id);

        var decision = Mock.Of<IMedicalDecisionIssued>(m =>
            m.EmployeeId == away.Id && m.MedicalRef == medicalRef && m.EffectiveDate == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
            && m.SourceSystem == "HR.Health" && m.CorrelationId == Guid.NewGuid().ToString() && m.SchemaVersion == 1 && m.Notes == "نتائج سريرية");
        await new MedicalDecisionIssuedConsumer(db.Context, NullLogger<MedicalDecisionIssuedConsumer>.Instance).Consume(Context(decision));

        db.Context.ChangeTracker.Clear();
        Assert.Equal(EmploymentStatus.Suspended, (await db.Context.Employees.SingleAsync(e => e.Id == away.Id)).CurrentStatus);
        Assert.Equal(records, await db.Context.EmploymentRecords.CountAsync(r => r.EmployeeId == away.Id));
        var row = await db.Context.EmploymentStatusHistories.SingleAsync(h => h.EmployeeId == away.Id);
        Assert.Equal(("Suspended", "Suspended"), (row.OldStatus, row.NewStatus));
        Assert.Contains(line, row.Reason);
        Assert.DoesNotContain("نتائج سريرية", row.Reason);
    }

    [Theory]
    [InlineData("Retirement")]
    [InlineData("FitnessForDuty")]
    [InlineData("LimitedDuties")]
    [InlineData("Compensation")]
    public async Task A_single_recommendation_changes_no_status_whatever_its_type(string type)
    {
        await using var db = new Db();
        // FitnessForDuty once returned a suspended employee to Active: D-TBH-1 takes that away too.
        var employee = NewEmployee(EmploymentStatus.Suspended);
        db.Context.Employees.Add(employee);
        await db.Context.SaveChangesAsync();

        await new MedicalRecommendationIssuedConsumer(db.Context, NullLogger<MedicalRecommendationIssuedConsumer>.Instance)
            .Consume(Context(Recommendation(employee.Id, type)));

        db.Context.ChangeTracker.Clear();
        Assert.Equal(EmploymentStatus.Suspended, (await db.Context.Employees.SingleAsync(e => e.Id == employee.Id)).CurrentStatus);
        var row = await db.Context.EmploymentStatusHistories.SingleAsync(h => h.EmployeeId == employee.Id);
        Assert.Equal(("Suspended", "Suspended"), (row.OldStatus, row.NewStatus));
        Assert.Contains(MedicalEmploymentEffectRules.RecommendationNote, row.Reason);
        // PLAN-78 (P-8): no employment record for any type, and the details never reach the history row.
        Assert.False(await db.Context.EmploymentRecords.AnyAsync(r => r.EmployeeId == employee.Id && r.PositionTitle.Contains("مهام محدودة")));
        Assert.DoesNotContain("تقرير الطبيب", row.Reason);
    }
}
