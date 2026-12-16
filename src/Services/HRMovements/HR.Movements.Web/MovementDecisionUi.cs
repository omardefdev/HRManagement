using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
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

    /// <summary>
    /// What a page showed as its conflicts, posted back with the decision: an opaque digest of the other movements' ids (a page
    /// never carries the reference of a movement outside the caller's scope, not even in a hidden field).
    /// </summary>
    public static string Fingerprint(IEnumerable<MovementConflict> conflicts)
    {
        var ids = string.Join(',', conflicts.Select(c => c.Other.Id.ToString("N")).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        return ids.Length == 0 ? "none" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ids)))[..16];
    }

    /// <summary>
    /// The outcome on the page. A refusal names every reason in Arabic, a conflict outside the caller's scope by its kind and
    /// «خارج نطاقك» only (<see cref="MovementConflictVisibility"/>); when the page posted what it showed and the decision found
    /// something else, the answer says so.
    /// </summary>
    public static async Task AnswerAsync(
        Controller controller, MovementsDbContext db, MovementDecisionOutcome outcome, string success, string? shown = null)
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

        var reasons = outcome.Conflicts.Count > 0
            ? (await MovementConflictVisibility.ForCallerAsync(controller.HttpContext, db, outcome.Conflicts)).Select(c => c.Text).ToList()
            : outcome.Reasons;
        var message = string.Join(" | ", reasons);
        if (shown is not null && outcome.Conflicts.Count > 0 && !string.Equals(shown, Fingerprint(outcome.Conflicts), StringComparison.Ordinal))
            message = ChangedSincePage + message;
        controller.TempData[outcome.IsWarning ? "Warning" : "Error"] = message;
    }

    /// <summary>
    /// PLAN-72 (P-7): the panel a details page shows before its buttons when an opening decision is still possible — what the
    /// decision would meet now. Read without the lock: it may be stale, and the decision checks again.
    /// </summary>
    /// <param name="payEstimate">PLAN-73 (P-8): a transfer's pay estimate, shown beside the conflicts and the eligibility.</param>
    public static async Task<MovementDecisionPanel> PanelAsync(
        Controller controller, MovementsDbContext db, MovementConflictGuard guard, OpenMovement candidate,
        TransferPayEstimateView? payEstimate = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(guard);
        var (eligibility, conflicts) = await guard.PreviewAsync(candidate, controller.HttpContext.RequestAborted);
        var visible = await MovementConflictVisibility.ForCallerAsync(controller.HttpContext, db, conflicts);
        return new MovementDecisionPanel(
            MovementConflictRules.ReferenceOf(candidate.Id), eligibility.Reasons, eligibility.Notices, visible, Fingerprint(conflicts))
        {
            PayEstimate = payEstimate,
        };
    }
}

/// <summary>PLAN-72 (P-7): what the details page's panel shows.</summary>
public sealed record MovementDecisionPanel(
    string Reference,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Notices,
    IReadOnlyList<VisibleConflict> Conflicts,
    string Fingerprint)
{
    public bool Clear => Reasons.Count == 0 && Conflicts.Count == 0 && (PromotionChecks is null || PromotionChecks.All(c => c.Passed));

    /// <summary>PLAN-73 (P-8): a transfer's pay estimate (PLAN-74: and a promotion's; null for the other movements).</summary>
    public TransferPayEstimateView? PayEstimate { get; init; }

    /// <summary>PLAN-74 (P-5): a promotion's eligibility checks, each with its measure and its source (null for the other movements).</summary>
    public IReadOnlyList<HR.Movements.Domain.Services.PromotionCheckOutcome>? PromotionChecks { get; init; }

    /// <summary>PLAN-74 (P-6): a promotion's held position, in the words the page shows (null for the other movements).</summary>
    public string? HoldText { get; init; }
}

/// <summary>One conflict as the caller may see it: its text, and a link to the other movement only when it is in his scope.</summary>
public sealed record VisibleConflict(string Text, string? Controller, Guid? Id);
