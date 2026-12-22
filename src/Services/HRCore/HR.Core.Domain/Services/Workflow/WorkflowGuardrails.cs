namespace HR.Core.Domain.Services.Workflow;

/// <summary>What a definition of one entity type must keep: the floor of steps, the role of the last step, mandatory roles.</summary>
public sealed record WorkflowGuardrail(
    string EntityType,
    int MinSteps,
    string? LastStepRole = null,
    IReadOnlyList<string>? RequiredRoles = null,
    IReadOnlyDictionary<string, int>? MinStepsByCode = null,
    bool RequiresDistinctApprovers = false,
    string? FirstStepRole = null,
    int? MaxSteps = null,
    IReadOnlyList<string>? AllowedStepRoles = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? RequiredRolesByCode = null,
    IReadOnlyDictionary<string, string>? LastStepRoleByCode = null)
{
    /// <summary>PLAN-75 (D-75-1): the role of the last step, which one code of the type may name differently (the final authority).</summary>
    public string? LastStepRoleFor(string? workflowCode) =>
        workflowCode is not null && LastStepRoleByCode is not null && LastStepRoleByCode.TryGetValue(workflowCode, out var role)
            ? role
            : LastStepRole;

    public int MinStepsFor(string? workflowCode) =>
        workflowCode is not null && MinStepsByCode is not null && MinStepsByCode.TryGetValue(workflowCode, out var min)
            ? min
            : MinSteps;

    /// <summary>The roles every definition of the type must hold, and those this code adds.</summary>
    public IReadOnlyList<string> RequiredRolesFor(string? workflowCode) =>
        workflowCode is not null && RequiredRolesByCode is not null && RequiredRolesByCode.TryGetValue(workflowCode, out var roles)
            ? [.. RequiredRoles ?? [], .. roles]
            : RequiredRoles ?? [];
}

/// <summary>
/// PLAN-43 (G-WF-04): the limits of each entity type, a tested table kept in code. They are a working default reviewed with the
/// owner, not a legal value. PLAN-45 (D-WF-2): custody and loss are exactly the logistics officer, then the management approver.
/// PLAN-46 (D-WF-1): a card stays with the card office or above, discipline runs from compliance to the authority, and a sensitive
/// separation passes compliance. PLAN-75 (D-75-1): a suspension's chain (three steps) and a dismissal's (four, with the legal review) end at
/// the final disciplinary authority and keep the administrative approver.
/// </summary>
public static class WorkflowGuardrails
{
    private const string ManagementApprover = "hr-management-approver";
    private const string Compliance = "compliance";
    private const string AdminLogistics = "admin-logistics";
    private const string IdCard = "idcard";
    private const string Admin = "hr-admin";
    private const string DecisionAuthority = "er-decision-authority";

    private static readonly IReadOnlyDictionary<string, WorkflowGuardrail> Table =
        new WorkflowGuardrail[]
        {
            new("RecruitmentRequisition", 2, ManagementApprover),
            new("EstablishmentChangeRequest", 2, ManagementApprover),
            new("RecruitmentCompetition", 2, ManagementApprover),
            new("CompetitionResultVersion", 2, ManagementApprover),
            new("OfferLetter", 2, ManagementApprover, MinStepsByCode: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["RECRUITMENT-OFFER-OVERRIDE-APPROVAL"] = 3
            }),
            new("SelectionCommitteeSession", 3, ManagementApprover),
            new("RecruitmentAppeal", 1, Compliance),
            new("AssetAssignment", 2, ManagementApprover, RequiresDistinctApprovers: true, FirstStepRole: AdminLogistics, MaxSteps: 2),
            new("AssetLossReport", 2, ManagementApprover, RequiresDistinctApprovers: true, FirstStepRole: AdminLogistics, MaxSteps: 2),
            new("CardRequest", 1, AllowedStepRoles: [IdCard, ManagementApprover]),
            new("DisciplinaryAction", 2, ManagementApprover, RequiresDistinctApprovers: true, FirstStepRole: Compliance,
                MinStepsByCode: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["DISCIPLINARY-APPROVAL-MAJOR"] = 3,
                    ["DISCIPLINARY-APPROVAL-DISMISSAL"] = 4
                },
                RequiredRolesByCode: new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["DISCIPLINARY-APPROVAL-MAJOR"] = [ManagementApprover],
                    ["DISCIPLINARY-APPROVAL-DISMISSAL"] = [Admin, ManagementApprover]
                },
                LastStepRoleByCode: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["DISCIPLINARY-APPROVAL-MAJOR"] = DecisionAuthority,
                    ["DISCIPLINARY-APPROVAL-DISMISSAL"] = DecisionAuthority
                }),
            new("SeparationRecord", 2, ManagementApprover, RequiredRolesByCode: new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["SEPARATION-APPROVAL-SENSITIVE"] = [Compliance]
            })
        }.ToDictionary(g => g.EntityType, StringComparer.OrdinalIgnoreCase);

    /// <summary>Any other known type: one step, and the roles still come from the catalog.</summary>
    public static WorkflowGuardrail For(string entityType) =>
        Table.TryGetValue(entityType, out var guardrail) ? guardrail : new WorkflowGuardrail(entityType, 1);

    public static IReadOnlyCollection<WorkflowGuardrail> All => [.. Table.Values];
}
