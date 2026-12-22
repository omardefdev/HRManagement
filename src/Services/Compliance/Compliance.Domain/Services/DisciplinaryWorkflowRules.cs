using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

public static class DisciplinaryWorkflowRules
{
    /// <summary>PLAN-46: a warning — compliance, then the administrative approver.</summary>
    public const string WarningWorkflowCode = "DISCIPLINARY-APPROVAL";

    /// <summary>PLAN-75 (D-75-1): a suspension, and a penalty with no name of its own — the chain ends at the final authority.</summary>
    public const string MajorWorkflowCode = "DISCIPLINARY-APPROVAL-MAJOR";

    /// <summary>PLAN-75 (D-75-1): a dismissal — the legal review before the two last steps, ending at the final authority.</summary>
    public const string DismissalWorkflowCode = "DISCIPLINARY-APPROVAL-DISMISSAL";

    /// <summary>PLAN-75 (D-75-1): the authority follows the penalty.</summary>
    public static string WorkflowCodeFor(ActionType actionType) => actionType switch
    {
        ActionType.Warning => WarningWorkflowCode,
        ActionType.Dismissal => DismissalWorkflowCode,
        _ => MajorWorkflowCode
    };

    /// <summary>One of the three disciplinary chains (an outcome of another code is not checked against the type).</summary>
    public static bool IsDisciplinaryCode(string? workflowCode) =>
        workflowCode is WarningWorkflowCode or MajorWorkflowCode or DismissalWorkflowCode;

    /// <summary>The chain a code names, as the decision's page shows it.</summary>
    public static string ChainLabel(string? workflowCode) => workflowCode switch
    {
        WarningWorkflowCode => "الامتثال ثم الاعتماد الإداري",
        MajorWorkflowCode => "الامتثال ثم الاعتماد الإداري ثم السلطة التأديبية",
        DismissalWorkflowCode => "الامتثال ثم المراجعة القانونية ثم الاعتماد الإداري ثم السلطة التأديبية",
        _ => "—"
    };

    public static bool CanIssue(AppealStatus status) =>
        status == AppealStatus.None;

    // PLAN-75 (P-8): the appeal's flag of PLAN-46 (CanAppeal, CanDecide) is gone: an appeal is a record with its window, decided by an
    // authority who took no part in the decision (DisciplinaryDecisionRules).

    /// <summary>PLAN-46: the employee and the type change only before the approval, or after a rejection.</summary>
    public static bool CanEdit(DisciplinaryApprovalStatus approval) =>
        approval is DisciplinaryApprovalStatus.Draft or DisciplinaryApprovalStatus.Rejected;

    /// <summary>PLAN-46: a rejected action is corrected and submitted again under the next number.</summary>
    public static bool CanSubmit(DisciplinaryApprovalStatus approval) =>
        approval is DisciplinaryApprovalStatus.Draft or DisciplinaryApprovalStatus.Rejected;

    public static bool CanWithdraw(DisciplinaryApprovalStatus approval) =>
        approval == DisciplinaryApprovalStatus.PendingApproval;

    public static bool IsSuspension(ActionType actionType) =>
        actionType == ActionType.Suspension;

    public static bool IsDismissal(ActionType actionType) =>
        actionType == ActionType.Dismissal;

    public static bool HasPayrollImpact(ActionType actionType) =>
        actionType is ActionType.Suspension or ActionType.Dismissal;
}
