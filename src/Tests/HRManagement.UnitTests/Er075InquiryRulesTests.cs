using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.TestSupport.Workflow;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-75 (P-4, G-ER-01): no decision without a closed inquiry, with its record, about the same employee, backing no other decision; the
/// investigator who closed it never approves the decision; only the assigned investigator closes it, with the record and a conclusion.
/// </summary>
[Collection("TenantFlow")]
public sealed class Er075InquiryRulesTests
{
    private static readonly Guid Tenant = Guid.Parse("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid Creator = Guid.Parse("75000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Checker = Guid.Parse("75000000-0000-4000-8000-0000000000c2");
    private static readonly Guid Authority = Guid.Parse("75000000-0000-4000-8000-0000000000c3");
    private static readonly Guid InvestigatorUser = Guid.Parse("75000000-0000-4000-8000-0000000000c4");
    private static readonly Guid InvestigatorEmployee = Guid.Parse("75000000-0000-4000-8000-0000000000e4");

    private static ComplianceDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ComplianceDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static DisciplinaryApprovalService Service(ComplianceDbContext db, FakeWorkflowApprovalClient engine) =>
        new(db, engine, Mock.Of<IPublishEndpoint>(), NullLogger<DisciplinaryApprovalService>.Instance, Er076Sanctions.Resolver(db));

    private static DisciplinaryInquiry Inquiry(Guid employee, DisciplinaryInquiryStatus status = DisciplinaryInquiryStatus.Closed) => new()
    {
        TenantId = Tenant,
        EmployeeId = employee,
        Subject = "تحقيق",
        InvestigatorEmployeeId = InvestigatorEmployee,
        Status = status,
        Hearing = status == DisciplinaryInquiryStatus.Closed ? InquiryHearing.Heard : null,
        RecordFileId = status == DisciplinaryInquiryStatus.Closed ? Guid.NewGuid() : null,
        Conclusion = status == DisciplinaryInquiryStatus.Closed ? "ثبتت المخالفة" : null,
        ClosedBy = status == DisciplinaryInquiryStatus.Closed ? InvestigatorUser : null,
        ClosedAt = status == DisciplinaryInquiryStatus.Closed ? DateTime.UtcNow : null
    };

    private static async Task<DisciplinaryAction> DraftAsync(ComplianceDbContext db, Guid employee, Guid? inquiryId)
    {
        var action = new DisciplinaryAction
        {
            TenantId = Tenant,
            EmployeeId = employee,
            InquiryId = inquiryId,
            ActionType = ActionType.Warning,
            // PLAN-76 (P-6): a decision names a type of the published (lab) catalogue.
            SanctionTypeId = await Er076Sanctions.TypeIdAsync(db, Tenant, Er076Sanctions.Warn),
            IssuedAt = DateTime.UtcNow,
            ApprovalStatus = DisciplinaryApprovalStatus.Draft,
            CreatedBy = Creator
        };
        db.DisciplinaryActions.Add(action);
        await db.SaveChangesAsync();
        return action;
    }

    [Fact]
    public async Task A_decision_with_no_inquiry_an_open_one_or_another_employees_is_never_submitted()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var open = Inquiry(employee, DisciplinaryInquiryStatus.Open);
        var others = Inquiry(Guid.NewGuid());
        db.DisciplinaryInquiries.AddRange(open, others);
        await db.SaveChangesAsync();
        var engine = new FakeWorkflowApprovalClient();

        foreach (var inquiryId in new Guid?[] { null, open.Id, others.Id })
        {
            var draft = await DraftAsync(db, employee, inquiryId);
            var result = await Service(db, engine).SubmitAsync(draft, Creator, null);
            Assert.False(result.Success);
            Assert.Equal(DisciplinaryInquiryRules.NoClosedInquiryMessage, result.Error);
        }

        Assert.Empty(engine.Starts);
    }

    [Fact]
    public async Task One_inquiry_backs_one_decision()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var inquiry = Inquiry(employee);
        db.DisciplinaryInquiries.Add(inquiry);
        await db.SaveChangesAsync();
        await DraftAsync(db, employee, inquiry.Id);
        var second = await DraftAsync(db, employee, inquiry.Id);
        var engine = new FakeWorkflowApprovalClient();

        var result = await Service(db, engine).SubmitAsync(second, Creator, null);

        Assert.Equal(DisciplinaryInquiryRules.InquiryUsedMessage, result.Error);
        Assert.Empty(engine.Starts);
    }

    [Fact]
    public async Task The_investigator_is_excluded_and_the_approvers_see_the_inquiry()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var inquiry = Inquiry(employee);
        inquiry.Conclusion = new string('م', 900);
        db.DisciplinaryInquiries.Add(inquiry);
        await db.SaveChangesAsync();
        var draft = await DraftAsync(db, employee, inquiry.Id);
        var engine = new FakeWorkflowApprovalClient();

        var result = await Service(db, engine).SubmitAsync(draft, Creator, null);

        Assert.True(result.Success, result.Error);
        var start = Assert.Single(engine.Starts);
        Assert.Contains(InvestigatorUser, start.ExcludedApproverUserIds);
        Assert.Equal("سُمعت أقواله", start.Facts!["inquiryHearing"]);
        Assert.True(start.Facts["inquiryConclusion"].Length <= 200);
        Assert.All(start.Facts, f => Assert.True(f.Value.Length <= 200, f.Key));
    }

    [Fact]
    public async Task An_approval_the_investigator_took_part_in_is_refused_and_publishes_nothing()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var inquiry = Inquiry(employee);
        db.DisciplinaryInquiries.Add(inquiry);
        var action = new DisciplinaryAction
        {
            TenantId = Tenant,
            EmployeeId = employee,
            InquiryId = inquiry.Id,
            ActionType = ActionType.Warning,
            // PLAN-76 (P-6): a decision names a type of the published (lab) catalogue.
            SanctionTypeId = await Er076Sanctions.TypeIdAsync(db, Tenant, Er076Sanctions.Warn),
            IssuedAt = DateTime.UtcNow,
            ApprovalStatus = DisciplinaryApprovalStatus.PendingApproval,
            WorkflowInstanceId = Guid.NewGuid(),
            SubmissionNo = 1,
            SubmittedBy = Creator,
            SubmittedAt = DateTime.UtcNow,
            CreatedBy = Creator
        };
        db.DisciplinaryActions.Add(action);
        await db.SaveChangesAsync();
        var publish = new Mock<IPublishEndpoint>(MockBehavior.Strict);
        var service = new DisciplinaryApprovalService(db, new FakeWorkflowApprovalClient(), publish.Object, NullLogger<DisciplinaryApprovalService>.Instance, Er076Sanctions.Resolver(db));

        await service.ApplyOutcomeAsync(FakeWorkflowApprovalClient.Outcome("DisciplinaryAction", action.Id, action.WorkflowInstanceId.Value,
            WorkflowApprovalOutcomes.Approved, Tenant, Authority,
            decisions: [new(1, "compliance", InvestigatorUser, "Approved", DateTime.UtcNow), new(2, "hr-management-approver", Authority, "Approved", DateTime.UtcNow)]));

        db.ChangeTracker.Clear();
        var refused = await db.DisciplinaryActions.SingleAsync();
        Assert.Equal(DisciplinaryApprovalStatus.Rejected, refused.ApprovalStatus);
        Assert.Null(refused.OutcomePublishedAt);
    }

    /// <summary>
    /// Review: an instance started for the decision's earlier type (a start whose answer was lost, then the draft edited to a dismissal)
    /// never approves it: the outcome's chain must be the type's.
    /// </summary>
    [Fact]
    public async Task An_approval_on_another_chain_than_the_types_is_refused_and_publishes_nothing()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var inquiry = Inquiry(employee);
        db.DisciplinaryInquiries.Add(inquiry);
        var action = new DisciplinaryAction
        {
            TenantId = Tenant,
            EmployeeId = employee,
            InquiryId = inquiry.Id,
            ActionType = ActionType.Dismissal,
            SanctionTypeId = await Er076Sanctions.TypeIdAsync(db, Tenant, Er076Sanctions.Dismiss),
            IssuedAt = DateTime.UtcNow,
            ApprovalStatus = DisciplinaryApprovalStatus.PendingApproval,
            WorkflowInstanceId = Guid.NewGuid(),
            SubmissionNo = 1,
            SubmittedBy = Creator,
            SubmittedAt = DateTime.UtcNow,
            CreatedBy = Creator,
            ExpeditedExecution = true,
            ExpeditedReason = "سبب"
        };
        db.DisciplinaryActions.Add(action);
        await db.SaveChangesAsync();
        var publish = new Mock<IPublishEndpoint>(MockBehavior.Strict);
        var service = new DisciplinaryApprovalService(db, new FakeWorkflowApprovalClient(), publish.Object, NullLogger<DisciplinaryApprovalService>.Instance, Er076Sanctions.Resolver(db));
        var outcome = new WorkflowOutcomeDecision(Tenant, "DisciplinaryAction", action.Id, action.WorkflowInstanceId.Value, "DISCIPLINARY-APPROVAL",
            WorkflowApprovalOutcomes.Approved, Authority, DateTime.UtcNow, null,
            [new(1, "compliance", Checker, "Approved", DateTime.UtcNow), new(2, "hr-management-approver", Authority, "Approved", DateTime.UtcNow)], null);

        await service.ApplyOutcomeAsync(outcome);

        db.ChangeTracker.Clear();
        var refused = await db.DisciplinaryActions.SingleAsync();
        Assert.Equal(DisciplinaryApprovalStatus.Rejected, refused.ApprovalStatus);
        Assert.Equal(DisciplinaryApprovalService.StaleChainReason, refused.RejectionReason);
        Assert.Null(refused.OutcomePublishedAt);
    }

    /// <summary>Review: the participants accumulate over the rounds — a step taker of a rejected round never decides the appeal.</summary>
    [Fact]
    public async Task The_participants_of_every_round_are_kept()
    {
        await using var db = NewDb();
        var employee = Guid.NewGuid();
        var inquiry = Inquiry(employee);
        db.DisciplinaryInquiries.Add(inquiry);
        await db.SaveChangesAsync();
        var draft = await DraftAsync(db, employee, inquiry.Id);
        var engine = new FakeWorkflowApprovalClient();
        var service = Service(db, engine);
        Assert.True((await service.SubmitAsync(draft, Creator, null)).Success);
        var firstRoundChecker = Guid.NewGuid();
        await service.ApplyOutcomeAsync(FakeWorkflowApprovalClient.Outcome("DisciplinaryAction", draft.Id, draft.WorkflowInstanceId!.Value,
            WorkflowApprovalOutcomes.Rejected, Tenant, Authority, "ناقص",
            [new(1, "compliance", firstRoundChecker, "Approved", DateTime.UtcNow), new(2, "hr-management-approver", Authority, "Rejected", DateTime.UtcNow)]));
        Assert.True((await service.SubmitAsync(draft, Creator, null)).Success);
        await service.ApplyOutcomeAsync(FakeWorkflowApprovalClient.Outcome("DisciplinaryAction", draft.Id, draft.WorkflowInstanceId!.Value,
            WorkflowApprovalOutcomes.Approved, Tenant, Approver(),
            decisions: [new(1, "compliance", Checker, "Approved", DateTime.UtcNow), new(2, "hr-management-approver", Approver(), "Approved", DateTime.UtcNow)]));

        db.ChangeTracker.Clear();
        var stored = DisciplinaryDecisionRules.ParseDeciders((await db.DisciplinaryActions.SingleAsync()).ApprovalDeciders);
        Assert.Contains(firstRoundChecker, stored);
        Assert.Contains(Authority, stored);
        Assert.Contains(Checker, stored);
        Assert.Contains(Creator, stored);
    }

    private static Guid Approver() => Guid.Parse("75000000-0000-4000-8000-0000000000c9");

    [Fact]
    public void Only_the_assigned_investigator_closes_an_open_inquiry()
    {
        var inquiry = Inquiry(Guid.NewGuid(), DisciplinaryInquiryStatus.Open);

        Assert.Null(DisciplinaryInquiryRules.CheckCloser(inquiry, InvestigatorEmployee));
        Assert.Equal(DisciplinaryInquiryRules.NotTheInvestigatorMessage, DisciplinaryInquiryRules.CheckCloser(inquiry, Guid.NewGuid()));
        Assert.Equal(DisciplinaryInquiryRules.NoEmployeeMessage, DisciplinaryInquiryRules.CheckCloser(inquiry, null));
        inquiry.Status = DisciplinaryInquiryStatus.Closed;
        Assert.Equal(DisciplinaryInquiryRules.NotOpenMessage, DisciplinaryInquiryRules.CheckCloser(inquiry, InvestigatorEmployee));
    }

    [Fact]
    public void A_close_needs_the_hearing_the_record_and_a_conclusion()
    {
        Assert.Equal(DisciplinaryInquiryRules.HearingRequiredMessage, DisciplinaryInquiryRules.CheckClosing(null, Guid.NewGuid(), "خلاصة"));
        Assert.Equal(DisciplinaryInquiryRules.NoRecordMessage, DisciplinaryInquiryRules.CheckClosing(InquiryHearing.WaivedInWriting, null, "خلاصة"));
        Assert.Equal(DisciplinaryInquiryRules.NoRecordMessage, DisciplinaryInquiryRules.CheckClosing(InquiryHearing.Heard, Guid.Empty, "خلاصة"));
        Assert.Equal(DisciplinaryInquiryRules.ConclusionRequiredMessage, DisciplinaryInquiryRules.CheckClosing(InquiryHearing.Heard, Guid.NewGuid(), " "));
        Assert.Null(DisciplinaryInquiryRules.CheckClosing(InquiryHearing.Heard, Guid.NewGuid(), "خلاصة"));
    }

    [Fact]
    public void The_subject_never_investigates_himself()
    {
        var employee = Guid.NewGuid();
        Assert.Equal(DisciplinaryInquiryRules.SubjectCannotInvestigateMessage, DisciplinaryInquiryRules.CheckAssignment(employee, employee));
        Assert.Null(DisciplinaryInquiryRules.CheckAssignment(employee, Guid.NewGuid()));
    }

    [Fact]
    public void The_two_roles_reach_named_compliance_pages_only()
    {
        Assert.True(HRManagement.ServiceDefaults.GatewayComplianceErPaths.TryGetPolicy("GET", "/ui/compliance/DisciplinaryInquiries", out var list));
        Assert.Equal(HRManagement.ServiceDefaults.HrManagementPolicies.ComplianceInquiryAccess, list);
        Assert.True(HRManagement.ServiceDefaults.GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryInquiries/Close/{Guid.NewGuid()}", out var close));
        Assert.Equal(HRManagement.ServiceDefaults.HrManagementPolicies.ComplianceInquiryClose, close);
        Assert.True(HRManagement.ServiceDefaults.GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryAppeals/Decide/{Guid.NewGuid()}", out var decide));
        Assert.Equal(HRManagement.ServiceDefaults.HrManagementPolicies.ComplianceAppealDecide, decide);

        foreach (var (method, path) in new[]
                 {
                     ("POST", "/ui/compliance/DisciplinaryInquiries/Create"),
                     ("POST", $"/ui/compliance/DisciplinaryInquiries/Assign/{Guid.NewGuid()}"),
                     ("GET", "/ui/compliance/Complaints"),
                     ("GET", $"/ui/compliance/DisciplinaryActions/Details/{Guid.NewGuid()}"),
                     ("GET", "/ui/compliance/DisciplinaryInquiries/Details/not-a-guid"),
                     ("GET", $"/ui/compliance/DisciplinaryInquiries/Index/{Guid.NewGuid()}"),
                     ("GET", "/ui/compliance/DsarRequests"),
                 })
            Assert.False(HRManagement.ServiceDefaults.GatewayComplianceErPaths.TryGetPolicy(method, path, out _), path);
    }
}
