using HR.Core.Domain.Entities;

namespace HR.Core.Domain.Services;

/// <summary>
/// PLAN-74 (P-6): <b>one definition of a free funded position</b>, read by recruitment (a requisition on it), by a separation's
/// compensation (the reinstatement re-takes its position) and by a promotion (the hold). A position is free when it is <c>Vacant</c> with no
/// occupant (a frozen one is not vacant), no requisition is in a blocking status on it, no promotion holds it, and — when the reader names
/// one — it belongs to that budget year. A position held for a promotion cannot be requisitioned, and a requisitioned one cannot be held.
/// </summary>
public static class FundedPositionAvailability
{
    public const string HeldForPromotion = "المنصب محجوز لترفيع معتمد؛ لا يُطلب له شاغر ولا يشغله غيره";

    /// <param name="underBlockingRequisition">A requisition in <c>RequisitionWorkflowRules.BlockingStatuses</c> is on the position.</param>
    /// <param name="heldForPromotion">A promotion's active hold is on the position (other than the reader's own, for that promotion).</param>
    /// <param name="budgetYear">The budget year the reader takes positions from; null: any (as recruitment's form accepts today).</param>
    public static bool IsFree(FundedPosition position, bool underBlockingRequisition, bool heldForPromotion, int? budgetYear = null)
    {
        ArgumentNullException.ThrowIfNull(position);
        return position.Status == FundedPositionStatus.Vacant
               && position.OccupantEmployeeId is null
               && !underBlockingRequisition
               && !heldForPromotion
               && (budgetYear is null || position.BudgetYear == budgetYear);
    }
}
