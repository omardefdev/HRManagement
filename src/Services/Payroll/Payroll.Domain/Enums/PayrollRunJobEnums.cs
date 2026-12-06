using System.ComponentModel.DataAnnotations;

namespace Payroll.Domain.Enums;

public enum PayrollRunJobStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending = 0,
    [Display(Name = "قيد التنفيذ")]
    Running = 1,
    [Display(Name = "متوقف مؤقتاً")]
    Paused = 2,
    [Display(Name = "مكتمل")]
    Completed = 3,
    [Display(Name = "فشل")]
    Failed = 4,
    [Display(Name = "ملغى")]
    Cancelled = 5
}

public enum PayrollRunJobPhase
{
    [Display(Name = "لقطة")]
    Snapshot = 0,
    [Display(Name = "حساب")]
    Calculate = 1,
    [Display(Name = "تحقق")]
    Validate = 2,
    [Display(Name = "ترحيل")]
    Post = 3,
    [Display(Name = "صرف")]
    Pay = 4
}

public enum PayrollRunPartitionStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending = 0,
    [Display(Name = "قيد التنفيذ")]
    Running = 1,
    [Display(Name = "مكتمل")]
    Completed = 2,
    [Display(Name = "فشل")]
    Failed = 3,
    [Display(Name = "ملغى")]
    Cancelled = 4
}

/// <summary>
/// Lifecycle of a disbursement batch. A batch only reaches a terminal paid state once the bank
/// or treasury has confirmed settlement; flipping straight from Pending to Processed reported
/// money as paid while no transfer had been attempted.
/// </summary>
public enum PaymentBatchStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending = 0,

    /// <summary>Legacy terminal value. Retained so historical rows keep their meaning; new code
    /// must use <see cref="Settled"/>, which is only reachable through the banking cycle.</summary>
    [Display(Name = "مسدّد")]
    Processed = 1,

    [Display(Name = "فشل")]
    Failed = 2,
    [Display(Name = "معكوس")]
    Reversed = 3,

    /// <summary>Payment order handed to the channel; awaiting acknowledgement.</summary>
    [Display(Name = "مُرسَل")]
    Submitted = 4,

    /// <summary>Channel acknowledged receipt. Money has not moved yet.</summary>
    [Display(Name = "مُستَلَم")]
    Acked = 5,

    /// <summary>Channel confirmed settlement. This is the only state that means "paid".</summary>
    [Display(Name = "مسدّد")]
    Settled = 6,

    /// <summary>Channel rejected the order; nothing was paid.</summary>
    [Display(Name = "مرفوض")]
    Rejected = 7,

    /// <summary>Funds were returned after settlement (bad account, recall).</summary>
    [Display(Name = "مُرتَجَع")]
    Returned = 8,

    /// <summary>
    /// PLAN-56 (D-PAY-16): a batch that never left for the channel, voided when its run's reversal was approved. Final: nothing was
    /// paid by it and nothing is to be recovered.
    /// </summary>
    [Display(Name = "مُبطَل")]
    Voided = 9
}

/// <summary>Legal transitions for <see cref="PaymentBatchStatus"/>.</summary>
public static class PaymentBatchTransitions
{
    private static readonly Dictionary<PaymentBatchStatus, PaymentBatchStatus[]> Allowed = new()
    {
        // PLAN-56 (D-PAY-16): a batch that has not left (pending, failed, rejected by the channel) can be voided by an approved
        // reversal of its run. Nothing leads out of Voided, and nothing leads into it from a batch the channel holds or has paid.
        [PaymentBatchStatus.Pending] = [PaymentBatchStatus.Submitted, PaymentBatchStatus.Failed, PaymentBatchStatus.Voided],
        [PaymentBatchStatus.Submitted] = [PaymentBatchStatus.Acked, PaymentBatchStatus.Rejected, PaymentBatchStatus.Failed],
        [PaymentBatchStatus.Acked] = [PaymentBatchStatus.Settled, PaymentBatchStatus.Rejected, PaymentBatchStatus.Failed],
        [PaymentBatchStatus.Settled] = [PaymentBatchStatus.Returned, PaymentBatchStatus.Reversed],
        [PaymentBatchStatus.Processed] = [PaymentBatchStatus.Reversed],
        [PaymentBatchStatus.Rejected] = [PaymentBatchStatus.Submitted, PaymentBatchStatus.Voided],
        [PaymentBatchStatus.Returned] = [PaymentBatchStatus.Submitted],
        [PaymentBatchStatus.Failed] = [PaymentBatchStatus.Submitted, PaymentBatchStatus.Voided],
        [PaymentBatchStatus.Reversed] = [],
        [PaymentBatchStatus.Voided] = []
    };

    public static bool CanTransition(PaymentBatchStatus from, PaymentBatchStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>
    /// PLAN-56 (D-PAY-16): the states of a batch that has not left for the channel. Its run can still be reversed; the batch is voided.
    /// </summary>
    public static bool HasNotLeft(PaymentBatchStatus status) => CanTransition(status, PaymentBatchStatus.Voided);

    /// <summary>States in which money is considered to have left the treasury.</summary>
    public static bool IsPaid(PaymentBatchStatus status) =>
        status is PaymentBatchStatus.Settled or PaymentBatchStatus.Processed;
}

public enum PaymentBatchKind
{
    [Display(Name = "صرف")]
    Disbursement = 0,
    [Display(Name = "عكس")]
    Reversal = 1
}

/// <summary>
/// PLAN-58 (§1, P-5): where a payment batch came from. Every batch made since this plan is made by <c>PaymentBatchIssuer</c> with an
/// explicit source; PLAN-64 adds its final settlement through the same interface. Stored as an integer (a new column, PLAN-57's rule).
/// </summary>
public enum PaymentBatchSource
{
    /// <summary>A batch older than PLAN-58 (the posting's, or one the removed partial disbursement made).</summary>
    [Display(Name = "قديمة")]
    Legacy = 0,

    /// <summary>The posting of a payroll run: one order per line, to the line's pinned account.</summary>
    [Display(Name = "ترحيل تشغيل الرواتب")]
    PayrollRunPosted = 1,

    /// <summary>A demo or acceptance seed's batch, made at construction by <c>PaymentBatch.Seeded</c>.</summary>
    [Display(Name = "بيانات أولية")]
    Seeded = 2,

    /// <summary>PLAN-64 (§4): an end-of-service settlement's payment request — no run, one order for its net to the verified account.</summary>
    [Display(Name = "تسوية نهائية")]
    FinalSettlement = 3,
}

/// <summary>PLAN-58 (§2): which sending a bank file carries. Stored as an integer (a new table).</summary>
public enum PaymentBatchFileKind
{
    /// <summary>The batch's first sending (<c>process</c>).</summary>
    [Display(Name = "الإرسال الأول")]
    Initial = 0,

    /// <summary>Orders whose hold was lifted after the first sending (<c>submit-held</c>).</summary>
    [Display(Name = "ملف تكميلي للمُفرَج عنهم")]
    HeldRelease = 1,

    /// <summary>A reissue approved by four eyes (D-PAY-19): the same orders, a new sequence; the file before it is superseded.</summary>
    [Display(Name = "إعادة إصدار")]
    Reissue = 2,
}
