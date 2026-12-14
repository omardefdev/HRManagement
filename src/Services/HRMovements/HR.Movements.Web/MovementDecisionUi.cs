using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace HR.Movements.Web;

/// <summary>
/// PLAN-72 (P-5, P-7): how a decision's outcome reaches the page — the success text with a leave's notice, or every reason of
/// the refusal in Arabic (the same texts as the details panel). The panel is read without the lock: when the page posted
/// what it showed and the decision found something else, the answer says so.
/// </summary>
public static class MovementDecisionUi
{
    public const string ShownField = "shownConflicts";
    public const string ChangedSincePage = "تغيّر الوضع منذ عرض الصفحة: ";

    public static MovementDecision Decision(TransferRequest t, MovementDecisionMode mode) =>
        new(HR.Movements.Domain.Enums.MovementKind.Transfer, t.Id, t.TenantId, t.EmployeeId, mode);

    public static MovementDecision Decision(SecondmentRequest s, MovementDecisionMode mode) =>
        new(HR.Movements.Domain.Enums.MovementKind.Secondment, s.Id, s.TenantId, s.EmployeeId, mode);

    public static MovementDecision Decision(LoanAssignmentRequest l, MovementDecisionMode mode) =>
        new(HR.Movements.Domain.Enums.MovementKind.Loan, l.Id, l.TenantId, l.EmployeeId, mode);

    public static MovementDecision Decision(DelegationRequest d, MovementDecisionMode mode) =>
        new(HR.Movements.Domain.Enums.MovementKind.Delegation, d.Id, d.TenantId, d.EmployeeId, mode);

    public static MovementDecision Decision(PromotionRequest p, MovementDecisionMode mode) =>
        new(HR.Movements.Domain.Enums.MovementKind.Promotion, p.Id, p.TenantId, p.EmployeeId, mode);

    /// <summary>What a page shows as its conflicts, posted back with the decision: the other movements' references.</summary>
    public static string Fingerprint(IEnumerable<MovementConflict> conflicts) =>
        string.Join(',', conflicts.Select(c => c.Other.Reference).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    public static void Answer(Controller controller, MovementDecisionOutcome outcome, string success, string? shown = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Applied)
        {
            controller.TempData["Success"] = success;
            if (outcome.Notices.Count > 0)
                controller.TempData["Warning"] = string.Join(" | ", outcome.Notices);
            return;
        }

        var message = outcome.Message;
        if (shown is not null && outcome.Conflicts.Count > 0 && !string.Equals(shown, Fingerprint(outcome.Conflicts), StringComparison.Ordinal))
            message = ChangedSincePage + message;
        controller.TempData[outcome.IsWarning ? "Warning" : "Error"] = message;
    }
}
