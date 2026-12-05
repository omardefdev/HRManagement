using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Services.EndOfService;

/// <summary>
/// PLAN-64 (§3, §4): the settlement's state machine and its holds. A hold keeps the stage it holds (<see cref="EndOfServiceSettlement.StatusBeforeHold"/>):
/// an approval acts on that stage (a held draft becomes a held approved settlement) and the hold's end returns it to its stage, so the
/// approver need not wait for the clearance and nothing is paid before it closes. Two holds: the clearance not closed
/// («بانتظار براءة الذمة», D-SEP-5, fail-closed — none heard counts as not closed) and an estate («بانتظار حصر الإرث», wave 2).
/// </summary>
public static class EosSettlementRules
{
    public const string ClearanceHold = "بانتظار براءة الذمة";
    public const string EstateHold = "بانتظار حصر الإرث";
    public const string LegacyRefusal = "تسوية قديمة (قبل PLAN-64) — للقراءة فقط: لا تُعتمد ولا تُصرف ولا يُعاد حسابها";

    /// <summary>The settlement's holds now (its payee and its clearance), applied to its status: held when any, its stage back when none.
    /// A paid, cancelled or legacy settlement is never touched.</summary>
    public static void ApplyHolds(EndOfServiceSettlement settlement)
    {
        if (settlement.IsLegacy || settlement.Status is EosStatus.Paid or EosStatus.Cancelled)
            return;

        var reasons = new List<string>();
        if (settlement.PayeeKind == EosPayeeKind.Estate)
            reasons.Add(EstateHold);
        if (!SeparationClearanceState.IsClosed(settlement.ClearanceStatus))
            reasons.Add(ClearanceHold);

        if (reasons.Count > 0)
        {
            if (settlement.Status != EosStatus.OnHold)
            {
                settlement.StatusBeforeHold = settlement.Status;
                settlement.Status = EosStatus.OnHold;
            }

            settlement.HoldReason = string.Join("؛ ", reasons);
            return;
        }

        if (settlement.Status == EosStatus.OnHold)
        {
            settlement.Status = settlement.StatusBeforeHold ?? EosStatus.Draft;
            settlement.StatusBeforeHold = null;
        }

        settlement.HoldReason = null;
    }

    /// <summary>Moves the settlement's stage to <paramref name="stage"/>, held or not.</summary>
    public static void MoveStage(EndOfServiceSettlement settlement, EosStatus stage)
    {
        if (settlement.Status == EosStatus.OnHold)
            settlement.StatusBeforeHold = stage;
        else
            settlement.Status = stage;
    }

    /// <summary>The people who may not approve it: its creator, its calculator and its recalculator, when they are people.</summary>
    public static IEnumerable<Guid> Makers(EndOfServiceSettlement settlement)
    {
        foreach (var person in new[] { settlement.CreatedBy, settlement.CalculatedBy, settlement.RecalculatedBy })
        {
            if (person is Guid id && id != Guid.Empty)
                yield return id;
        }
    }
}
