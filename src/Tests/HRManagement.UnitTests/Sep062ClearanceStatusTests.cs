using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (§3, P-9): the clearance in HR.Contracts — the status whatever the order of reports and closures, the two services, a withdrawn
/// item, a closure that never reopens or closes twice, PLAN-60's rule for AssetsReturned and ItAccessRevoked (they complete with their
/// clearance, not on the acknowledgement alone), and the record that completes on its date with its clearance open (D-SEP-5).
/// </summary>
public sealed class Sep062ClearanceStatusTests
{
    private static SeparationClearanceItem Item(string service, SeparationClearanceItemStatus status) =>
        new() { Service = service, ItemRef = Guid.NewGuid().ToString("N"), Status = status };

    [Fact]
    public void The_status_waits_for_both_services_and_counts_a_withdrawn_item_as_settled()
    {
        var al = SeparationClearanceRules.AdminLogistics;
        var it = SeparationClearanceRules.ItInfra;
        Assert.Equal(SeparationClearanceStatus.NotStarted, SeparationClearanceRules.Compute([], []));
        Assert.Equal(SeparationClearanceStatus.NotStarted, SeparationClearanceRules.Compute([], [Item(al, SeparationClearanceItemStatus.Closed)]));
        Assert.Equal(SeparationClearanceStatus.Open, SeparationClearanceRules.Compute([al], []));
        Assert.Equal(SeparationClearanceStatus.Closed, SeparationClearanceRules.Compute([al, it], []));
        Assert.Equal(SeparationClearanceStatus.Open, SeparationClearanceRules.Compute([al, it], [Item(al, SeparationClearanceItemStatus.Open)]));
        Assert.Equal(SeparationClearanceStatus.Closed, SeparationClearanceRules.Compute([al, it],
            [Item(al, SeparationClearanceItemStatus.Closed), Item(it, SeparationClearanceItemStatus.Withdrawn)]));
        Assert.True(SeparationClearanceRules.IsServiceClear(it, [al, it], [Item(al, SeparationClearanceItemStatus.Open)]));
        Assert.False(SeparationClearanceRules.IsServiceClear(al, [al, it], [Item(al, SeparationClearanceItemStatus.Open)]));
        Assert.False(SeparationClearanceRules.IsServiceClear(it, [al], []));
    }

    [Theory]
    [InlineData("admin-logistics:open=2", 2)]
    [InlineData("it-infra:perm=3:open=1", 1)]
    [InlineData("admin-logistics:clear", 0)]
    [InlineData("it-infra:perm=0:clear", 0)]
    [InlineData("payroll:settlement:1", null)]
    public void The_open_count_of_an_acknowledgement(string evidence, int? open) =>
        Assert.Equal(open, SeparationClearanceRules.OpenInEvidence(evidence));

    // ── The consumer, over HR.Contracts' context (PLAN-60's harness).

    private sealed class Published
    {
        public List<string> Statuses { get; } = new();
    }

    private static async Task<SeparationRecord> ExecutingAsync(Sep060ApprovalHarness h)
    {
        var record = await Sep060Approved.ApprovedAsync(h, Guid.NewGuid());
        await h.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var tracked = await db.SeparationRecords.SingleAsync(r => r.Id == record.Id);
            SeparationWorkflowRules.Transition(tracked, SeparationStatus.Executing, Guid.NewGuid(), "تنفيذ");
            db.SeparationSagaStates.Add(new SeparationSagaState
            {
                CorrelationId = record.Id,
                SeparationRecordId = record.Id,
                CurrentState = "AwaitingParties",
                TenantId = Sep060ApprovalHarness.Tenant,
                EmployeeId = record.EmployeeId,
                SeparationType = "Termination",
                PendingParties = "",
                CompletedParties = string.Join(',', new SeparationSagaOptions().MandatoryParties)
            });
            await db.SaveChangesAsync();
        });
        return record;
    }

    private static ConsumeContext<T> Context<T>(T message, Published published) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ISeparationClearanceStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((values, _) => published.Statuses.Add((string)values.GetType().GetProperty("Status")!.GetValue(values)!))
            .Returns(Task.CompletedTask);
        return context.Object;
    }

    private static Task ReportAsync(Sep060ApprovalHarness h, Published published, SeparationRecord record, string service, params string[] itemRefs) =>
        h.InScopeAsync(sp => new SeparationClearanceConsumer(sp.GetRequiredService<ContractsDbContext>(), NullLogger<SeparationClearanceConsumer>.Instance)
            .Consume(Context(Mock.Of<ISeparationClearanceItemsReported>(m =>
                m.SeparationRecordId == record.Id && m.EmployeeId == record.EmployeeId && m.Service == service && m.ReportedAt == DateTime.UtcNow
                && m.Items == itemRefs.Select(r => new SeparationClearanceReportedItem
                {
                    ItemType = service == ProcessParties.ItInfra ? SeparationClearanceItemTypes.Device : SeparationClearanceItemTypes.Asset,
                    ItemRef = r,
                    Description = "بند " + r,
                    IsPrivileged = service == ProcessParties.AdminLogistics
                }).ToArray()), published)));

    private static Task CloseAsync(Sep060ApprovalHarness h, Published published, SeparationRecord record, string service, string itemRef,
        string resolution = SeparationClearanceResolutions.Returned, string evidence = "receipt-1") =>
        h.InScopeAsync(sp => new SeparationClearanceConsumer(sp.GetRequiredService<ContractsDbContext>(), NullLogger<SeparationClearanceConsumer>.Instance)
            .Consume(Context(Mock.Of<ISeparationClearanceItemClosed>(m =>
                m.SeparationRecordId == record.Id && m.EmployeeId == record.EmployeeId && m.Service == service && m.ItemRef == itemRef
                && m.Resolution == resolution && m.EvidenceRef == evidence && m.ClosedAt == DateTime.UtcNow), published)));

    private static Task AckAsync(Sep060ApprovalHarness h, SeparationRecord record, string party, string evidence) =>
        h.InScopeAsync(sp => new SeparationPartyAckChecklistConsumer(sp.GetRequiredService<ContractsDbContext>(),
                NullLogger<SeparationPartyAckChecklistConsumer>.Instance)
            .Consume(Mock.Of<ConsumeContext<ISeparationPartyCompleted>>(c =>
                c.Message == Mock.Of<ISeparationPartyCompleted>(m => m.SeparationRecordId == record.Id && m.Party == party && m.EvidenceRef == evidence)
                && c.CancellationToken == CancellationToken.None)));

    private static Task<List<SeparationClearanceItem>> ItemsAsync(Sep060ApprovalHarness h, Guid record) =>
        h.InScopeAsync(sp => sp.GetRequiredService<ContractsDbContext>().SeparationClearanceItems.AsNoTracking()
            .Where(i => i.SeparationRecordId == record).ToListAsync());

    [Fact]
    public async Task Reports_then_closures_open_then_close_the_clearance_and_publish_each_change()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);

        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        Assert.Equal(SeparationClearanceStatus.Open, (await h.ReadAsync(record.Id)).ClearanceStatus);
        await ReportAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1");
        await CloseAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        Assert.Equal(SeparationClearanceStatus.Open, (await h.ReadAsync(record.Id)).ClearanceStatus);
        await CloseAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1");

        Assert.Equal(SeparationClearanceStatus.Closed, (await h.ReadAsync(record.Id)).ClearanceStatus);
        Assert.Equal(["Open", "Closed"], published.Statuses);
        var items = await ItemsAsync(h, record.Id);
        Assert.All(items, i => Assert.Equal(SeparationClearanceItemStatus.Closed, i.Status));
        Assert.All(items, i => Assert.Equal("receipt-1", i.EvidenceRef));
    }

    [Fact]
    public async Task A_closure_before_its_report_makes_a_closed_row_and_the_report_does_not_reopen_it()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);

        await CloseAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        Assert.Equal(SeparationClearanceStatus.NotStarted, (await h.ReadAsync(record.Id)).ClearanceStatus);
        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await ReportAsync(h, published, record, ProcessParties.ItInfra);

        var item = Assert.Single(await ItemsAsync(h, record.Id));
        Assert.Equal(SeparationClearanceItemStatus.Closed, item.Status);
        Assert.Equal("بند asset-assignment:a1", item.Description);
        Assert.True(item.IsPrivileged);
        Assert.Equal(SeparationClearanceStatus.Closed, (await h.ReadAsync(record.Id)).ClearanceStatus);
    }

    [Fact]
    public async Task A_second_closure_or_a_second_report_changes_nothing_and_withdrawn_settles_an_item()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);
        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await ReportAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1");
        await CloseAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1", SeparationClearanceResolutions.Withdrawn, "separation-compensated");
        await CloseAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1", SeparationClearanceResolutions.Returned, "later");

        var items = await ItemsAsync(h, record.Id);
        Assert.Equal(2, items.Count);
        var device = items.Single(i => i.Service == ProcessParties.ItInfra);
        Assert.Equal((SeparationClearanceItemStatus.Withdrawn, "separation-compensated"), (device.Status, device.EvidenceRef));
        Assert.Equal(SeparationClearanceStatus.Open, (await h.ReadAsync(record.Id)).ClearanceStatus);
        await CloseAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1", SeparationClearanceResolutions.Lost, "loss-report:x");
        Assert.Equal(SeparationClearanceStatus.Closed, (await h.ReadAsync(record.Id)).ClearanceStatus);
    }

    [Fact]
    public async Task AssetsReturned_waits_for_its_clearance_and_an_acknowledgement_with_nothing_open_completes_ItAccessRevoked_at_once()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);

        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await AckAsync(h, record, ProcessParties.AdminLogistics, "admin-logistics:open=1");
        var assets = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AssetsReturned);
        Assert.False(assets.IsCompleted);
        Assert.Equal("بنود مفتوحة: 1", assets.Notes);

        await ReportAsync(h, published, record, ProcessParties.ItInfra);
        await AckAsync(h, record, ProcessParties.ItInfra, "it-infra:perm=0:clear");
        var it = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.ItAccessRevoked);
        Assert.Equal((true, "it-infra:perm=0:clear"), (it.IsCompleted, it.EvidenceRef));

        await CloseAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        assets = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AssetsReturned);
        Assert.True(assets.IsCompleted);
        Assert.Equal("admin-logistics:open=1;clearance:closed", assets.EvidenceRef);
        Assert.Null(assets.CompletedBy);
    }

    [Fact]
    public async Task The_record_completes_on_its_date_with_its_clearance_open_and_the_two_items_stay_open()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);
        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await ReportAsync(h, published, record, ProcessParties.ItInfra, "user-device:d1");
        await AckAsync(h, record, ProcessParties.AdminLogistics, "admin-logistics:open=1");

        await h.InScopeAsync(sp => new SeparationSagaFinalizedConsumer(sp.GetRequiredService<ContractsDbContext>(),
                sp.GetRequiredService<IContractsRepository>(), NullLogger<SeparationSagaFinalizedConsumer>.Instance)
            .Consume(Mock.Of<ConsumeContext<ISeparationSagaFinalized>>(c =>
                c.Message == Mock.Of<ISeparationSagaFinalized>(m => m.SeparationRecordId == record.Id && m.Success)
                && c.CancellationToken == CancellationToken.None)));

        var saved = await h.ReadAsync(record.Id);
        Assert.Equal(SeparationStatus.Completed, saved.Status);
        Assert.Equal(SeparationClearanceStatus.Open, saved.ClearanceStatus);
        Assert.False((await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AssetsReturned)).IsCompleted);
        Assert.False((await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.ItAccessRevoked)).IsCompleted);
        Assert.True((await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.InsuranceClosed)).IsCompleted);
        Assert.True((await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.PayrollSettled)).IsCompleted);
    }

    [Fact]
    public async Task An_acknowledgement_after_the_finalize_replaces_only_its_placeholder_with_the_partys_evidence()
    {
        await using var h = new Sep060ApprovalHarness();
        var published = new Published();
        var record = await ExecutingAsync(h);
        await ReportAsync(h, published, record, ProcessParties.AdminLogistics, "asset-assignment:a1");
        await ReportAsync(h, published, record, ProcessParties.ItInfra);
        await AckAsync(h, record, ProcessParties.Payroll, "payroll:settled");

        // The finalize is consumed first: the parties not yet recorded get saga:{Party}.
        await h.InScopeAsync(sp => new SeparationSagaFinalizedConsumer(sp.GetRequiredService<ContractsDbContext>(),
                sp.GetRequiredService<IContractsRepository>(), NullLogger<SeparationSagaFinalizedConsumer>.Instance)
            .Consume(Mock.Of<ConsumeContext<ISeparationSagaFinalized>>(c =>
                c.Message == Mock.Of<ISeparationSagaFinalized>(m => m.SeparationRecordId == record.Id && m.Success)
                && c.CancellationToken == CancellationToken.None)));
        var auth = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AccountDisabled);
        Assert.Equal((true, "saga:" + ProcessParties.AuthDirectory), (auth.IsCompleted, auth.EvidenceRef));
        var completedAt = auth.CompletedAt;

        await AckAsync(h, record, ProcessParties.AuthDirectory, "auth:idp-disabled:1");
        await AckAsync(h, record, ProcessParties.AdminLogistics, "admin-logistics:open=1");
        await AckAsync(h, record, ProcessParties.Payroll, "payroll:other");
        // IT.Infra reported nothing open, so the finalize closed its item: saga:IT.Infra;clearance:closed → the party's evidence, the suffix kept.
        await AckAsync(h, record, ProcessParties.ItInfra, "it-infra:perm=0:clear");
        Assert.Equal("it-infra:perm=0:clear;clearance:closed", (await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.ItAccessRevoked)).EvidenceRef);

        auth = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AccountDisabled);
        Assert.Equal((true, "auth:idp-disabled:1", completedAt, ProcessParties.AuthDirectory), (auth.IsCompleted, auth.EvidenceRef, auth.CompletedAt, auth.SourceSystem));
        var assets = await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.AssetsReturned);
        Assert.Equal((false, "admin-logistics:open=1", "بنود مفتوحة: 1"), (assets.IsCompleted, assets.EvidenceRef, assets.Notes));
        Assert.Equal("payroll:settled", (await Sep060Approved.ItemAsync(h, record.Id, SeparationStep.PayrollSettled)).EvidenceRef);
        Assert.Equal(SeparationStatus.Completed, (await h.ReadAsync(record.Id)).Status);
    }

    /// <summary>PLAN-62's meaning kept: HR.Health is a mandatory party with its own item. PLAN-63 (§3) adds HR.Contracts (nine parties) and
    /// appends its item after InsuranceClosed (InsuranceClosed is the one before last).</summary>
    [Fact]
    public void HR_Health_is_a_mandatory_party_with_its_item_after_PLAN_60s()
    {
        var parties = new SeparationSagaOptions().MandatoryParties;
        Assert.Equal(9, parties.Length);
        Assert.Contains(ProcessParties.Health, parties);
        var steps = Enum.GetValues<SeparationStep>();
        Assert.Equal(SeparationStep.InsuranceClosed, steps[^2]);
        Assert.Equal(SeparationStep.PendingRequestsClosed, steps[^1]);
        Assert.Equal(SeparationStepCompletionMode.PartyAck, SeparationChecklistDefaults.ModeFor(SeparationStep.InsuranceClosed));
        Assert.Equal(ProcessParties.Health, SeparationChecklistDefaults.PartyFor(SeparationStep.InsuranceClosed));
        Assert.Equal(("hr-health", 48), SeparationChecklistDefaults.GovernanceFor(SeparationStep.InsuranceClosed));
        Assert.Equal(SeparationStep.InsuranceClosed, SeparationChecklistDefaults.StepForParty(ProcessParties.Health));
    }
}
