using System.Text.Json;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Workflow.External;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Workflow;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-75 (P-6, D-75-1): the authority follows the penalty. A warning keeps PLAN-46's chain; a suspension and «other» end at the final
/// authority; a dismissal adds the legal review before the two last steps. Every chain requires distinct approvers.
/// </summary>
public sealed class Er075DefinitionSelectionTests
{
    [Theory]
    [InlineData(ActionType.Warning, "DISCIPLINARY-APPROVAL")]
    [InlineData(ActionType.Suspension, "DISCIPLINARY-APPROVAL-MAJOR")]
    [InlineData(ActionType.Other, "DISCIPLINARY-APPROVAL-MAJOR")]
    [InlineData(ActionType.Dismissal, "DISCIPLINARY-APPROVAL-DISMISSAL")]
    public void The_code_comes_from_the_type(ActionType type, string code)
    {
        Assert.Equal(code, DisciplinaryWorkflowRules.WorkflowCodeFor(type));
        Assert.Contains(code, ExternalApprovalTypes.Find(ExternalApprovalTypes.DisciplinaryActionEntityType)!.AllowedWorkflowCodes);
    }

    [Fact]
    public void The_final_authority_reaches_the_inbox_for_the_disciplinary_type_only()
    {
        var withAuthority = ExternalApprovalTypes.All.Where(t => t.AudienceRoles.Contains(HrManagementRoles.ErDecisionAuthority)).ToList();
        Assert.Equal([ExternalApprovalTypes.DisciplinaryActionEntityType], withAuthority.Select(t => t.EntityType));
    }

    [Fact]
    public async Task The_two_chains_are_seeded_published_with_their_roles_and_distinct_approvers()
    {
        await using var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await WorkflowPackSeeder.SeedAsync(db);
        await WorkflowPackSeeder.EnsureCrossServiceChainsAsync(db);

        foreach (var (code, roles) in new[]
                 {
                     ("DISCIPLINARY-APPROVAL", new[] { "compliance", "hr-management-approver" }),
                     ("DISCIPLINARY-APPROVAL-MAJOR", new[] { "compliance", "hr-management-approver", "er-decision-authority" }),
                     ("DISCIPLINARY-APPROVAL-DISMISSAL", new[] { "compliance", "hr-admin", "hr-management-approver", "er-decision-authority" }),
                 })
        {
            var definition = Assert.Single(await db.WorkflowDefinitions.Where(d => d.Code == code && d.IsPublished).ToListAsync());
            Assert.Equal("DisciplinaryAction", definition.DomainEntityType);
            Assert.True(definition.RequireDistinctApprovers, code);
            var steps = JsonSerializer.Deserialize<List<WorkflowStepSnapshot>>(definition.StepsJson)!;
            Assert.Equal(roles, steps.OrderBy(s => s.Level).Select(s => s.RoleRequired));
        }
    }

    /// <summary>A workflow administrator cannot publish a suspension's or a dismissal's chain that loses its authority or its legal review.</summary>
    [Theory]
    [InlineData("DISCIPLINARY-APPROVAL-MAJOR", "compliance,hr-management-approver,er-decision-authority", true)]
    [InlineData("DISCIPLINARY-APPROVAL-MAJOR", "compliance,hr-management-approver", false)]
    [InlineData("DISCIPLINARY-APPROVAL-MAJOR", "compliance,er-decision-authority", false)]
    [InlineData("DISCIPLINARY-APPROVAL-DISMISSAL", "compliance,hr-admin,hr-management-approver,er-decision-authority", true)]
    [InlineData("DISCIPLINARY-APPROVAL-DISMISSAL", "compliance,hr-management-approver,er-decision-authority", false)]
    [InlineData("DISCIPLINARY-APPROVAL-DISMISSAL", "compliance,hr-admin,er-decision-authority,hr-management-approver", false)]
    [InlineData("DISCIPLINARY-APPROVAL", "compliance,hr-management-approver", true)]
    [InlineData("DISCIPLINARY-APPROVAL", "compliance,er-decision-authority", false)]
    public void The_guardrail_keeps_each_chains_roles(string code, string roles, bool valid)
    {
        var steps = roles.Split(',').Select((role, i) => new WorkflowStepSnapshot { Level = i + 1, Name = "خطوة", RoleRequired = role }).ToList();
        var errors = HR.Core.Domain.Services.Workflow.WorkflowDefinitionValidator.Validate(
            new HR.Core.Domain.Services.Workflow.WorkflowDefinitionDraft(code, "اسم", "DisciplinaryAction", steps, []),
            HR.Core.Infrastructure.Services.Workflow.WorkflowDefinitionCatalog.KnownRoles,
            HR.Core.Infrastructure.Services.Workflow.WorkflowDefinitionCatalog.KnownEntityTypes);
        Assert.Equal(valid, errors.Count == 0);
    }

    [Fact]
    public async Task A_later_version_that_lost_the_final_authority_is_raised_back()
    {
        await using var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await WorkflowPackSeeder.SeedAsync(db);
        await WorkflowPackSeeder.EnsureVersionAsync(db, "DISCIPLINARY-APPROVAL-MAJOR",
            [WorkflowPackSeeder.MajorDisciplinaryChain[0], WorkflowPackSeeder.MajorDisciplinaryChain[1]], "test");

        await WorkflowPackSeeder.EnsureCrossServiceChainsAsync(db);

        var latest = await db.WorkflowDefinitions.Where(d => d.Code == "DISCIPLINARY-APPROVAL-MAJOR" && d.IsPublished).SingleAsync();
        Assert.Equal(3, latest.Version);
        Assert.Equal(HrManagementRoles.ErDecisionAuthority,
            JsonSerializer.Deserialize<List<WorkflowStepSnapshot>>(latest.StepsJson)!.OrderBy(s => s.Level).Last().RoleRequired);
    }
}
