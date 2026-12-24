using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-78 (P-10, P-12): HR.Contracts and a revised medical decision, on the harness of <see cref="Sep061InboundMappingTests"/>. The
/// separation whose source is the original report — a Draft with no later source — is cancelled with the revision's reason; one that moved
/// on, that carries later sources, or that only cites the report among its later sources gets one open intervention; nothing executed is
/// reversed; a revision of another code, or of a decision that opened nothing, changes nothing.
/// </summary>
public sealed class Tbh078RevisionContractsTests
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

    private static IMedicalDecisionIssued Retirement(Guid employee, Guid report) => Mock.Of<IMedicalDecisionIssued>(m =>
        m.EmployeeId == employee && m.MedicalRef == "MEDICAL_RETIREMENT" && m.CorrelationId == report.ToString()
        && m.EffectiveDate == new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "HR.Health" && m.Notes == "");

    private static IMedicalDecisionRevised Revised(Guid employee, Guid original, string code = "MEDICAL_RETIREMENT") =>
        Mock.Of<IMedicalDecisionRevised>(m =>
            m.EmployeeId == employee && m.OriginalDecisionId == original && m.RevisionId == Guid.NewGuid() && m.OriginalMedicalRef == code
            && m.RevisedAt == new DateTime(2026, 11, 27, 9, 0, 0, DateTimeKind.Utc) && m.SourceSystem == "HR.Health");

    private static Task IssueAsync(Sep060ApprovalHarness h, IMedicalDecisionIssued m) =>
        h.InScopeAsync(sp => new MedicalDecisionIssuedConsumer(sp.GetRequiredService<IMediator>(), NullLogger<MedicalDecisionIssuedConsumer>.Instance)
            .Consume(Context(m)));

    private static Task ReviseAsync(Sep060ApprovalHarness h, IMedicalDecisionRevised m) =>
        h.InScopeAsync(sp => new MedicalDecisionRevisedConsumer(
                sp.GetRequiredService<ContractsDbContext>(), sp.GetRequiredService<IMediator>(), NullLogger<MedicalDecisionRevisedConsumer>.Instance)
            .Consume(Context(m)));

    private static Task<SeparationRecord> RecordAsync(Sep060ApprovalHarness h, Guid employee) =>
        h.InScopeAsync(sp => sp.GetRequiredService<ContractsDbContext>().SeparationRecords.AsNoTracking().SingleAsync(r => r.EmployeeId == employee));

    private static Task<List<ProcessIntervention>> InterventionsAsync(Sep060ApprovalHarness h, Guid record) =>
        h.InScopeAsync(sp => sp.GetRequiredService<ContractsDbContext>().ProcessInterventions.AsNoTracking()
            .Where(i => i.CorrelationId == record).ToListAsync());

    [Fact]
    public async Task A_revision_cancels_the_draft_its_original_opened_with_the_revisions_reason()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var report = Guid.NewGuid();
        await IssueAsync(h, Retirement(employee, report));
        Assert.Equal(SeparationStatus.Draft, (await RecordAsync(h, employee)).Status);

        await ReviseAsync(h, Revised(employee, report));

        var record = await RecordAsync(h, employee);
        Assert.Equal(SeparationStatus.Cancelled, record.Status);
        Assert.Contains(MedicalDecisionRevisedConsumer.RevisedReason, record.CancellationReason ?? "");
        Assert.Empty(await InterventionsAsync(h, record.Id));
    }

    [Fact]
    public async Task A_separation_that_moved_on_is_flagged_once_for_a_person_and_never_reversed()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var report = Guid.NewGuid();
        await IssueAsync(h, Retirement(employee, report));
        await h.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var row = await db.SeparationRecords.SingleAsync(r => r.EmployeeId == employee);
            db.Entry(row).Property(nameof(SeparationRecord.Status)).CurrentValue = SeparationStatus.Completed;
            await db.SaveChangesAsync();
        });

        var revision = Revised(employee, report);
        await ReviseAsync(h, revision);
        await ReviseAsync(h, revision);

        var record = await RecordAsync(h, employee);
        Assert.Equal(SeparationStatus.Completed, record.Status);
        Assert.True(record.PostCompletionIssue);
        var flag = Assert.Single(await InterventionsAsync(h, record.Id));
        Assert.StartsWith(MedicalDecisionRevisedConsumer.FlagPrefix, flag.Reason);
        Assert.Equal(ProcessInterventionStatuses.Open, flag.Status);
    }

    [Fact]
    public async Task A_draft_that_carries_later_sources_is_flagged_not_cancelled()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var report = Guid.NewGuid();
        await IssueAsync(h, Retirement(employee, report));
        await h.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var row = await db.SeparationRecords.SingleAsync(r => r.EmployeeId == employee);
            db.Entry(row).Property(nameof(SeparationRecord.LaterSourceReferences)).CurrentValue = $"DisciplinaryAction:{Guid.NewGuid():D}";
            await db.SaveChangesAsync();
        });

        await ReviseAsync(h, Revised(employee, report));

        var record = await RecordAsync(h, employee);
        Assert.Equal(SeparationStatus.Draft, record.Status);
        Assert.Single(await InterventionsAsync(h, record.Id));
    }

    [Fact]
    public async Task A_record_that_only_cites_the_report_among_its_later_sources_is_flagged_never_cancelled()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var open = await h.DraftAsync(creator: Guid.NewGuid(), SeparationType.Termination, employee);
        var report = Guid.NewGuid();
        await IssueAsync(h, Retirement(employee, report));
        Assert.Contains($"MedicalCommitteeReport:{report:D}", (await RecordAsync(h, employee)).LaterSourceReferences);

        await ReviseAsync(h, Revised(employee, report));

        var record = await RecordAsync(h, employee);
        Assert.Equal(open.Id, record.Id);
        Assert.Equal(SeparationStatus.Draft, record.Status);
        Assert.Single(await InterventionsAsync(h, record.Id));
    }

    [Fact]
    public async Task Another_code_or_a_decision_with_no_separation_changes_nothing()
    {
        await using var h = new Sep060ApprovalHarness();
        var employee = Guid.NewGuid();
        var report = Guid.NewGuid();
        await IssueAsync(h, Retirement(employee, report));

        await ReviseAsync(h, Revised(employee, report, "LIMITED_DUTIES"));
        await ReviseAsync(h, Revised(Guid.NewGuid(), Guid.NewGuid()));

        var record = await RecordAsync(h, employee);
        Assert.Equal(SeparationStatus.Draft, record.Status);
        Assert.Empty(await InterventionsAsync(h, record.Id));
    }
}
