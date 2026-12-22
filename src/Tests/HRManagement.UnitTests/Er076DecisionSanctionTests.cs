using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Consumers;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.TestSupport.Integration;
using HRManagement.TestSupport.Workflow;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-6): a decision names a type of the catalogue published for the employee's regime, refused by name otherwise; its effect is frozen
/// when it is submitted, the approvers see it, the chain follows the category, and the effect's message carries it with its day.
/// </summary>
[Collection("TenantFlow")]
public sealed class Er076DecisionSanctionTests
{
    private static readonly Guid Tenant = Guid.Parse("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid Creator = Guid.Parse("76000000-0000-4000-8000-0000000000d1");
    private static readonly Guid Investigator = Guid.Parse("76000000-0000-4000-8000-0000000000d4");

    private static ComplianceDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ComplianceDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static DisciplinaryApprovalService Service(ComplianceDbContext db, FakeWorkflowApprovalClient engine, IPublishEndpoint? publish = null,
        FakeRegimeMode mode = FakeRegimeMode.Law50, bool labAllowed = true) =>
        new(db, engine, publish ?? Mock.Of<IPublishEndpoint>(), NullLogger<DisciplinaryApprovalService>.Instance,
            Er076Sanctions.Resolver(db, mode, labAllowed));

    private static async Task<DisciplinaryAction> DraftAsync(ComplianceDbContext db, string? code, string regime = "law50")
    {
        var inquiry = new DisciplinaryInquiry
        {
            TenantId = Tenant,
            EmployeeId = Guid.NewGuid(),
            Subject = "تحقيق",
            InvestigatorEmployeeId = Guid.NewGuid(),
            Status = DisciplinaryInquiryStatus.Closed,
            Hearing = InquiryHearing.Heard,
            RecordFileId = Guid.NewGuid(),
            Conclusion = "ثبتت المخالفة",
            ClosedBy = Investigator,
            ClosedAt = DateTime.UtcNow
        };
        var typeId = code is null ? (Guid?)null : await Er076Sanctions.TypeIdAsync(db, Tenant, code, regime);
        db.DisciplinaryInquiries.Add(inquiry);
        var action = new DisciplinaryAction
        {
            TenantId = Tenant,
            EmployeeId = inquiry.EmployeeId,
            InquiryId = inquiry.Id,
            ActionType = ActionType.Warning,
            SanctionTypeId = typeId,
            IssuedAt = DateTime.UtcNow,
            ApprovalStatus = DisciplinaryApprovalStatus.Draft,
            CreatedBy = Creator
        };
        db.DisciplinaryActions.Add(action);
        await db.SaveChangesAsync();
        return action;
    }

    [Fact]
    public async Task A_decision_without_a_type_of_the_employees_published_catalogue_is_refused_by_name()
    {
        await using var db = NewDb();
        var engine = new FakeWorkflowApprovalClient();

        var untyped = await DraftAsync(db, null);
        Assert.Equal(DisciplinarySanctionResolver.TypeRequiredMessage, (await Service(db, engine).SubmitAsync(untyped, Creator, null)).Error);

        var other = await DraftAsync(db, Er076Sanctions.Warn, regime: "law53");
        Assert.Equal(DisciplinarySanctionResolver.NotOfPublishedMessage, (await Service(db, engine).SubmitAsync(other, Creator, null)).Error);

        var warn = await DraftAsync(db, Er076Sanctions.Warn);
        Assert.Equal(DisciplinarySanctionResolver.NoRegimeMessage, (await Service(db, engine, mode: FakeRegimeMode.NoRegime).SubmitAsync(warn, Creator, null)).Error);
        Assert.Equal(DisciplinarySanctionResolver.RegimeUnreadableMessage, (await Service(db, engine, mode: FakeRegimeMode.Unavailable).SubmitAsync(warn, Creator, null)).Error);
        // A lab version serves only under the demo's and acceptance's profiles.
        Assert.Equal(DisciplinarySanctionResolver.NotOfPublishedMessage, (await Service(db, engine, labAllowed: false).SubmitAsync(warn, Creator, null)).Error);
        Assert.Empty(engine.Starts);
    }

    [Fact]
    public async Task No_published_version_for_the_regime_is_refused_by_name()
    {
        await using var db = NewDb();
        var warn = await DraftAsync(db, Er076Sanctions.Warn);
        foreach (var version in db.DisciplinaryCatalogVersions.Where(v => v.LegalRegimeId == "law50"))
            version.State = CatalogVersionState.Superseded;
        await db.SaveChangesAsync();

        var result = await Service(db, new FakeWorkflowApprovalClient()).SubmitAsync(warn, Creator, null);
        Assert.Equal(DisciplinarySanctionResolver.NoPublishedMessage, result.Error);
    }

    [Theory]
    [InlineData(Er076Sanctions.Warn, "DISCIPLINARY-APPROVAL", ActionType.Warning)]
    [InlineData(Er076Sanctions.Deduction10x3, "DISCIPLINARY-APPROVAL", ActionType.Other)]
    [InlineData(Er076Sanctions.Promotion12, "DISCIPLINARY-APPROVAL", ActionType.Other)]
    [InlineData(Er076Sanctions.Suspension10, "DISCIPLINARY-APPROVAL-MAJOR", ActionType.Suspension)]
    [InlineData(Er076Sanctions.Dismiss, "DISCIPLINARY-APPROVAL-DISMISSAL", ActionType.Dismissal)]
    public async Task The_submission_freezes_the_effect_and_the_chain_follows_the_category(string code, string chain, ActionType words)
    {
        await using var db = NewDb();
        var action = await DraftAsync(db, code);
        var engine = new FakeWorkflowApprovalClient();

        var result = await Service(db, engine).SubmitAsync(action, Creator, null);

        Assert.True(result.Success, result.Error);
        var start = Assert.Single(engine.Starts);
        Assert.Equal(chain, start.WorkflowCode);
        Assert.Equal(code is Er076Sanctions.Warn ? "تنبيه" : null, code is Er076Sanctions.Warn ? start.Facts!["sanctionName"] : null);
        Assert.Contains("sanctionLegalReference", start.Facts!.Keys);
        Assert.Contains("sanctionEffect", start.Facts.Keys);
        Assert.Equal("مختبري — ليست قيماً قانونية", start.Facts["sanctionLab"]);
        db.ChangeTracker.Clear();
        var saved = await db.DisciplinaryActions.SingleAsync(a => a.Id == action.Id);
        Assert.Equal(words, saved.ActionType);
        Assert.Equal(chain, saved.ApprovalWorkflowCode);
        var snapshot = SanctionEffectSnapshot.FromJson(saved.EffectSnapshotJson)!;
        Assert.Equal(code, snapshot.Code);
        Assert.True(snapshot.IsLab);
        Assert.Equal(25m, snapshot.MonthlyCapPercent);
        Assert.Equal(1, snapshot.LowestRank);
    }

    [Fact]
    public async Task The_snapshot_does_not_move_when_the_catalogue_changes_after_the_submission()
    {
        await using var db = NewDb();
        var action = await DraftAsync(db, Er076Sanctions.Deduction10x3);
        Assert.True((await Service(db, new FakeWorkflowApprovalClient()).SubmitAsync(action, Creator, null)).Success);
        var type = await db.DisciplinarySanctionTypes.SingleAsync(t => t.Id == action.SanctionTypeId);
        type.DeductionPercent = 20m;
        await db.SaveChangesAsync();

        db.ChangeTracker.Clear();
        var saved = await db.DisciplinaryActions.SingleAsync(a => a.Id == action.Id);
        Assert.Equal(10m, SanctionEffectSnapshot.FromJson(saved.EffectSnapshotJson)!.DeductionPercent);
    }

    [Fact]
    public async Task An_approval_from_the_wrong_category_chain_never_approves_a_typed_decision()
    {
        await using var db = NewDb();
        var action = await DraftAsync(db, Er076Sanctions.Deduction10x3);
        var engine = new FakeWorkflowApprovalClient();
        var service = Service(db, engine);
        var submitted = await service.SubmitAsync(action, Creator, null);
        Assert.True(submitted.Success, submitted.Error);

        await service.ApplyOutcomeAsync(new WorkflowOutcomeDecision(Tenant, DisciplinaryApprovalService.EntityType, action.Id, submitted.InstanceId!.Value,
            DisciplinaryWorkflowRules.MajorWorkflowCode, WorkflowApprovalOutcomes.Approved, Guid.NewGuid(), DateTime.UtcNow, null, [], null));

        db.ChangeTracker.Clear();
        var saved = await db.DisciplinaryActions.SingleAsync(a => a.Id == action.Id);
        Assert.Equal(DisciplinaryApprovalStatus.Rejected, saved.ApprovalStatus);
        Assert.Equal(DisciplinaryApprovalService.StaleChainReason, saved.RejectionReason);
    }

    [Fact]
    public async Task The_effects_message_carries_the_frozen_effect_and_its_day_and_an_untyped_one_carries_none()
    {
        var captured = new List<object>();
        var publish = new Mock<IPublishEndpoint>();
        publish.Setup(p => p.Publish<IDisciplinaryActionTaken>(It.IsAny<object>(), It.IsAny<IPipe<PublishContext<IDisciplinaryActionTaken>>>(), It.IsAny<CancellationToken>()))
            .Callback<object, IPipe<PublishContext<IDisciplinaryActionTaken>>, CancellationToken>((values, _, _) => captured.Add(values))
            .Returns(Task.CompletedTask);

        await using var db = NewDb();
        var action = await DraftAsync(db, Er076Sanctions.Suspension10);
        Assert.True((await Service(db, new FakeWorkflowApprovalClient()).SubmitAsync(action, Creator, null)).Success);
        var day = new DateOnly(2026, 12, 22);
        await DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync(publish.Object, action, day, default);

        var typed = captured.Single();
        var effect = (DisciplinaryEffectDto?)typed.GetType().GetProperty("Effect")!.GetValue(typed);
        Assert.NotNull(effect);
        Assert.Equal("LAB-SUSP-10", effect!.Code);
        Assert.Equal("Major", effect.Category);
        Assert.Equal(10, effect.SuspensionDays);
        Assert.Equal(0m, effect.SuspensionPayPercent);
        Assert.Equal(day, (DateOnly?)typed.GetType().GetProperty("EffectFrom")!.GetValue(typed));
        Assert.Equal("Suspension", typed.GetType().GetProperty("ActionType")!.GetValue(typed));
        Assert.Equal(day, action.EffectFrom);
        Assert.Equal(day.AddMonths(24), action.ErasureDueOn);

        var old = new DisciplinaryAction { TenantId = Tenant, EmployeeId = Guid.NewGuid(), ActionType = ActionType.Warning };
        await DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync(publish.Object, old, day, default);
        var untyped = captured[1];
        Assert.Null(untyped.GetType().GetProperty("Effect")!.GetValue(untyped));
        Assert.Null(untyped.GetType().GetProperty("EffectFrom")!.GetValue(untyped));
        Assert.Null(old.ErasureDueOn);
    }

    [Fact]
    public void A_never_erased_type_has_no_erasure_day_and_the_words_name_the_effect()
    {
        var dismissal = new SanctionEffectSnapshot { Code = "LAB-DISMISS", NameAr = "تسريح تأديبي", Category = SanctionCategory.Dismissal };
        Assert.Contains("لا يُمحى", dismissal.EffectInWords());
        Assert.Equal(ActionType.Dismissal, dismissal.ActionType);
        var round = SanctionEffectSnapshot.FromJson(dismissal.ToJson());
        Assert.Equal(dismissal, round);
        Assert.True(dismissal.ToJson().Length < SanctionEffectSnapshot.MaxJsonLength);
    }

    [Fact]
    public async Task The_decision_forms_lookup_of_a_published_type_loads_without_a_cycle()
    {
        // Found by the prod-like stack: the Create and Edit posts read the chosen type with its version and the version's types in a
        // no-tracking query, a cycle EF refuses — every valid post answered 500. The lookup is called as the form calls it.
        await using var db = NewDb();
        var warn = await Er076Sanctions.TypeIdAsync(db, Tenant, Er076Sanctions.Warn);
        var decisions = new DisciplinaryDecisionService(db, Mock.Of<IPublishEndpoint>(), Mock.Of<HRManagement.ServiceDefaults.IFileReferenceClient>(),
            Mock.Of<IWorkflowApprovalClient>(), Mock.Of<Microsoft.Extensions.Options.IOptionsMonitor<DisciplineOptions>>(), TimeProvider.System,
            NullLogger<DisciplinaryDecisionService>.Instance);
        var controller = new Compliance.Web.Controllers.DisciplinaryActionsController(db, Mock.Of<HRManagement.ServiceDefaults.IFileReferenceClient>(),
            Mock.Of<HRManagement.ServiceDefaults.Integration.IHrCoreLookupClient>(), null!, decisions, Er076Sanctions.Resolver(db));
        var lookup = typeof(Compliance.Web.Controllers.DisciplinaryActionsController).GetMethod("PublishedTypeAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        var found = await (Task<DisciplinarySanctionType?>)lookup.Invoke(controller, [warn])!;
        Assert.Equal(warn, found?.Id);
        Assert.Equal(CatalogVersionState.Published, found!.CatalogVersion!.State);
        Assert.Null(await (Task<DisciplinarySanctionType?>)lookup.Invoke(controller, [Guid.NewGuid()])!);
    }
}
