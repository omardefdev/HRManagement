using System.Diagnostics.Metrics;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.TestSupport.Integration;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§3-§5, P-7): every inbound source opens one Draft. A dismissal from Compliance, a medical committee's retirement, a judgment, a
/// resignation from another system — each with its source and its reference; the same source again opens nothing; an open record of the
/// employee takes the new reference; a permanent refusal (no employee, unknown, service ended) is counted and never retried; a refusal a
/// person can fix (HR.Core silent, a hold, no regime, a type the regime refuses) goes back to the broker. A disciplinary Draft is
/// submitted with its finality confirmed, on the sensitive chain.
/// </summary>
public sealed class Sep061InboundMappingTests
{
    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.SetupGet(c => c.MessageId).Returns(NewId.NextGuid());
        context.SetupGet(c => c.Headers).Returns(Mock.Of<Headers>());
        return context.Object;
    }

    private static IDisciplinaryActionTaken Action(Guid employee, Guid action, string type, DateTime issued) => Mock.Of<IDisciplinaryActionTaken>(m =>
        m.EmployeeId == employee && m.ActionId == action && m.ActionType == type && m.IssuedAt == issued && m.SourceSystem == "Compliance"
        && m.Notes == "قرار الفصل" && m.PenaltyDays == 0);

    private static IMedicalDecisionIssued Medical(Guid employee, string medicalRef, Guid report) => Mock.Of<IMedicalDecisionIssued>(m =>
        m.EmployeeId == employee && m.MedicalRef == medicalRef && m.CorrelationId == report.ToString()
        && m.EffectiveDate == new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "HR.Health"
        // PLAN-79 (P-7): a deprecated member a publisher still filled must not become the Draft's reason.
        && m.Notes == "نص سريري تجريبي");

    private static ILegalJudgmentIssued Judgment(Guid employee, Guid caseId) => Mock.Of<ILegalJudgmentIssued>(m =>
        m.EmployeeId == employee && m.JudgmentRef == "CASE-2026-00041" && m.CorrelationId == caseId.ToString()
        && m.EffectiveDate == new DateTime(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "Compliance");

    private static IResignationSubmitted Resignation(Guid employee, Guid request) => Mock.Of<IResignationSubmitted>(m =>
        m.EmployeeId == employee && m.CorrelationId == request.ToString() && m.Reason == "ظروف خاصة"
        && m.EffectiveDate == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "ESS");

    private static Task ConsumeAsync(Sep060ApprovalHarness h, IDisciplinaryActionTaken m) =>
        h.InScopeAsync(async sp =>
        {
            await new DisciplinaryDismissalSeparationConsumer(sp.GetRequiredService<IMediator>(), sp.GetRequiredService<SeparationClock>())
                .Consume(Context(m));
            return 0;
        });

    private static Task ConsumeAsync(Sep060ApprovalHarness h, IMedicalDecisionIssued m) =>
        h.InScopeAsync(async sp =>
        {
            await new MedicalDecisionIssuedConsumer(sp.GetRequiredService<IMediator>(), NullLogger<MedicalDecisionIssuedConsumer>.Instance).Consume(Context(m));
            return 0;
        });

    private static Task ConsumeAsync(Sep060ApprovalHarness h, ILegalJudgmentIssued m) =>
        h.InScopeAsync(async sp =>
        {
            await new LegalJudgmentIssuedConsumer(sp.GetRequiredService<IMediator>()).Consume(Context(m));
            return 0;
        });

    private static Task ConsumeAsync(Sep060ApprovalHarness h, IResignationSubmitted m) =>
        h.InScopeAsync(async sp =>
        {
            await new ResignationSubmittedConsumer(sp.GetRequiredService<IMediator>()).Consume(Context(m));
            return 0;
        });

    private static Task<List<SeparationRecord>> RecordsAsync(Sep060ApprovalHarness h) =>
        h.InScopeAsync(sp => sp.GetRequiredService<ContractsDbContext>().SeparationRecords.AsNoTracking().ToListAsync());

    /// <summary>The counter's increments while <paramref name="work"/> runs, by (source, reason).</summary>
    private static async Task<List<(string Source, string Reason)>> CountedAsync(Func<Task> work)
    {
        var seen = new List<(string, string)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == SeparationInboundMetrics.MeterName && instrument.Name == SeparationInboundMetrics.RejectedCounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            string? source = null, reason = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "source") source = tag.Value as string;
                if (tag.Key == "reason") reason = tag.Value as string;
            }

            lock (seen)
                seen.Add((source ?? "", reason ?? ""));
        });
        listener.Start();
        await work();
        return seen;
    }

    // ── The dismissal.

    [Fact]
    public async Task A_dismissal_opens_one_disciplinary_draft_with_its_source_and_its_damascus_date()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var action = Guid.NewGuid();

        // 22:30 UTC on 27 November is already 28 November in Damascus.
        await ConsumeAsync(h, Action(employee, action, "Dismissal", new DateTime(2026, 11, 27, 22, 30, 0, DateTimeKind.Utc)));

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Equal((SeparationType.Disciplinary, SeparationStatus.Draft, SeparationSourceKind.Compliance, (Guid?)action),
            (record.SeparationType, record.Status, record.SourceKind, record.SourceEntityId));
        Assert.Equal($"DisciplinaryAction:{action:D}", record.SourceReference);
        Assert.Equal(record.SourceReference, record.EvidenceReference);
        Assert.Equal(new DateOnly(2026, 11, 28), record.EffectiveDate);
        Assert.Null(record.CreatedBy);
        Assert.Null(record.SourceFinalityConfirmation);
        Assert.Equal("ApprovedInterim", record.LegalRuleStatus);
    }

    [Theory]
    [InlineData("Warning")]
    [InlineData("Suspension")]
    [InlineData("Other")]
    public async Task Any_other_action_opens_nothing(string type)
    {
        await using var h = new Sep060ApprovalHarness();
        await ConsumeAsync(h, Action(Guid.NewGuid(), Guid.NewGuid(), type, DateTime.UtcNow));
        Assert.Empty(await RecordsAsync(h));
    }

    [Fact]
    public async Task The_same_action_again_with_a_new_message_id_opens_nothing()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var action = Guid.NewGuid();
        var message = Action(employee, action, "Dismissal", new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc));

        await ConsumeAsync(h, message);
        await ConsumeAsync(h, message);

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Null(record.LaterSourceReferences);
    }

    [Fact]
    public async Task A_disciplinary_draft_is_submitted_with_its_finality_confirmed_on_the_sensitive_chain()
    {
        await using var h = new Sep060ApprovalHarness();
        await ConsumeAsync(h, Action(Guid.NewGuid(), Guid.NewGuid(), "Dismissal", new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc)));
        var id = (await RecordsAsync(h)).Single().Id;
        var submitter = Guid.NewGuid();

        var refused = await h.InScopeAsync(sp => sp.GetRequiredService<SeparationApprovalService>().SubmitAsync(id, submitter, default, "نهائي"));
        Assert.Equal((false, SeparationApprovalService.FinalityRequiredMessage), (refused.Success, refused.Error));
        Assert.Equal(SeparationStatus.Draft, (await h.ReadAsync(id)).Status);

        const string confirmation = "أقر بأن القرار نهائي — المرجع DA-2026-118 بتاريخ 2026-11-20";
        var submitted = await h.InScopeAsync(sp => sp.GetRequiredService<SeparationApprovalService>().SubmitAsync(id, submitter, default, confirmation));
        Assert.True(submitted.Success, submitted.Error);
        var record = await h.ReadAsync(id);
        Assert.Equal((SeparationStatus.PendingApproval, SeparationApprovalRouting.SensitiveCode, confirmation),
            (record.Status, record.WorkflowCode, record.SourceFinalityConfirmation));
    }

    // ── The medical committee.

    [Fact]
    public async Task A_committees_retirement_opens_one_medical_draft_and_limited_duties_opens_nothing()
    {
        await using var h = new Sep060ApprovalHarness();
        var retired = Guid.NewGuid();
        var report = Guid.NewGuid();

        await ConsumeAsync(h, Medical(retired, "MEDICAL_RETIREMENT", report));
        await ConsumeAsync(h, Medical(Guid.NewGuid(), "LIMITED_DUTIES", Guid.NewGuid()));
        await ConsumeAsync(h, Medical(Guid.NewGuid(), "RETURN_TO_WORK", Guid.NewGuid()));

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Equal((retired, SeparationType.Medical, SeparationSourceKind.Health, (Guid?)report),
            (record.EmployeeId, record.SeparationType, record.SourceKind, record.SourceEntityId));
        Assert.Equal($"MedicalCommitteeReport:{report:D}", record.EvidenceReference);
        // PLAN-79 (P-7, D-79-2): no reason from the message — HR writes the Draft's own.
        Assert.Null(record.Reason);
    }

    // ── The judgment.

    [Fact]
    public async Task A_judgment_with_no_employee_is_refused_for_good_and_counted()
    {
        await using var h = new Sep060ApprovalHarness();
        var counted = await CountedAsync(() => ConsumeAsync(h, Judgment(Guid.Empty, Guid.NewGuid())));

        Assert.Empty(await RecordsAsync(h));
        Assert.Contains(("Judicial", nameof(SeparationRefusalKind.EmployeeMissing)), counted);
    }

    [Fact]
    public async Task A_judgment_for_an_employee_opens_one_judicial_draft_by_its_reference()
    {
        await using var h = new Sep060ApprovalHarness();
        var caseId = Guid.NewGuid();
        await ConsumeAsync(h, Judgment(Guid.NewGuid(), caseId));

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Equal((SeparationSourceKind.Judicial, (Guid?)caseId, "CASE-2026-00041", "CASE-2026-00041"),
            (record.SourceKind, record.SourceEntityId, record.SourceReference, record.EvidenceReference));
    }

    // ── The resignation from another system.

    [Fact]
    public async Task A_resignation_from_another_system_opens_a_draft_whose_notice_waits_for_the_submission()
    {
        await using var h = new Sep060ApprovalHarness();
        var request = Guid.NewGuid();
        // Effective three days after the clock's day: the creation does not judge the notice; the submission does.
        await ConsumeAsync(h, Resignation(Guid.NewGuid(), request));

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Equal((SeparationSourceKind.Ess, (Guid?)request, $"Resignation:{request:D}"),
            (record.SourceKind, record.SourceEntityId, record.SourceReference));
        var submitted = await h.InScopeAsync(sp => sp.GetRequiredService<SeparationApprovalService>().SubmitAsync(record.Id, Guid.NewGuid()));
        Assert.False(submitted.Success);
        Assert.Contains("مهلة الإشعار", submitted.Error);
    }

    // ── The refusals.

    [Theory]
    [InlineData(SeparationRefusalKind.EmployeeUnknown)]
    [InlineData(SeparationRefusalKind.ServiceEnded)]
    public async Task An_unknown_employee_or_an_ended_service_is_refused_for_good_and_counted(SeparationRefusalKind kind)
    {
        await using var h = new Sep060ApprovalHarness();
        h.Gate = _ => SeparationGateResult.Refuse(kind, "مرفوض");

        var counted = await CountedAsync(() => ConsumeAsync(h, Action(Guid.NewGuid(), Guid.NewGuid(), "Dismissal", DateTime.UtcNow)));

        Assert.Empty(await RecordsAsync(h));
        Assert.Contains(("Compliance", kind.ToString()), counted);
    }

    [Theory]
    [InlineData(SeparationRefusalKind.Unverified)]
    [InlineData(SeparationRefusalKind.LegalHold)]
    public async Task HR_Cores_silence_or_a_legal_hold_goes_back_to_the_broker(SeparationRefusalKind kind)
    {
        await using var h = new Sep060ApprovalHarness();
        h.Gate = _ => SeparationGateResult.Refuse(kind, "يعاد المحاولة");

        var counted = await CountedAsync(() => Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumeAsync(h, Action(Guid.NewGuid(), Guid.NewGuid(), "Dismissal", DateTime.UtcNow))));

        Assert.Empty(await RecordsAsync(h));
        Assert.Empty(counted);
    }

    [Fact]
    public async Task No_classified_regime_or_a_type_the_regime_refuses_goes_back_to_the_broker()
    {
        await using var h = new Sep060ApprovalHarness();
        h.Regimes.Mode = FakeRegimeMode.NoRegime;
        var noRegime = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumeAsync(h, Medical(Guid.NewGuid(), "MEDICAL_RETIREMENT", Guid.NewGuid())));
        Assert.Equal(SeparationTypeCatalog.RegimeUnverifiedMessage, noRegime.Message);

        h.Regimes.Mode = FakeRegimeMode.Law50;
        var refusedType = await Assert.ThrowsAsync<InvalidOperationException>(() => h.InScopeAsync(async sp =>
        {
            await sp.GetRequiredService<IMediator>().Send(new ProcessSeparationRequestCommand(
                Guid.NewGuid(), SeparationType.EndOfContract, new DateOnly(2026, 12, 31), null, null,
                new SeparationRecordSource(SeparationSourceKind.Ess, Guid.NewGuid(), "x")));
            return 0;
        }));
        Assert.Equal(SeparationTypeCatalog.TypeNotAllowedMessage(SeparationType.EndOfContract, "law50"), refusedType.Message);
        Assert.Empty(await RecordsAsync(h));
    }

    // ── The open record.

    [Fact]
    public async Task An_open_record_of_the_employee_takes_the_new_reference_and_no_second_record_is_made()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var open = await h.DraftAsync(creator: Guid.NewGuid(), SeparationType.Termination, employee);
        var action = Guid.NewGuid();

        await ConsumeAsync(h, Action(employee, action, "Dismissal", new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc)));
        await ConsumeAsync(h, Action(employee, action, "Dismissal", new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc)));

        var record = Assert.Single(await RecordsAsync(h));
        Assert.Equal(open.Id, record.Id);
        var line = Assert.Single(record.LaterSourceReferences!.Split('\n'));
        Assert.Contains($"DisciplinaryAction:{action:D}", line);
        Assert.Equal(SeparationSourceKind.Manual, record.SourceKind);
    }
}
