using System.ComponentModel.DataAnnotations;

namespace HR.Contracts.Domain.Enums;

/// <summary>PLAN-71 (§1, P-4): what moved a leave balance — one ledger line per movement.</summary>
public enum LeaveBalanceEntryKind
{
    /// <summary>A balance opened from what it held before the ledger (the migration), the seed, or an approved opening file.</summary>
    [Display(Name = "رصيد افتتاحي")]
    Opening,

    /// <summary>The policy's entitlement for the year, in proportion to the service start date (at hire or at the year's opening).</summary>
    [Display(Name = "استحقاق")]
    Accrual,

    /// <summary>An approved leave's days.</summary>
    [Display(Name = "خصم إجازة")]
    Debit,

    /// <summary>A cancelled leave's days given back.</summary>
    [Display(Name = "إعادة أيام")]
    Credit,

    /// <summary>A correction recorded by one person and approved by another.</summary>
    [Display(Name = "تعديل معتمد")]
    Adjustment,

    /// <summary>Days moved from one year into the next at the year's closing (out of the old year, into the new one).</summary>
    [Display(Name = "ترحيل")]
    CarryOver,

    /// <summary>What remains of a closed year and is not carried over.</summary>
    [Display(Name = "سقوط")]
    Expiry
}

/// <summary>PLAN-71 (P-4): which number of the balance a line moves.</summary>
public enum LeaveBalanceSide
{
    [Display(Name = "الاستحقاق")]
    Entitlement,

    [Display(Name = "المستخدم")]
    Used
}

/// <summary>PLAN-71 (P-4): where a ledger line comes from; <c>SourceRef</c> names the item (a request, an adjustment, a run, an import).</summary>
public enum LeaveBalanceEntrySource
{
    [Display(Name = "طلب إجازة")]
    LeaveRequest,

    [Display(Name = "تعديل رصيد")]
    Adjustment,

    [Display(Name = "تشغيل السنة")]
    YearRun,

    [Display(Name = "ملف الأرصدة الافتتاحية")]
    OpeningImport,

    [Display(Name = "ترحيل البيانات")]
    Migration,

    [Display(Name = "البيانات التجريبية")]
    Seed,

    [Display(Name = "إصلاح طلب")]
    Repair,

    [Display(Name = "إنشاء فردي")]
    SingleCreate,

    [Display(Name = "التعيين")]
    Hire
}

/// <summary>PLAN-71 (P-5, P-6): the two steps of a leave year.</summary>
public enum LeaveYearStep
{
    [Display(Name = "فتح السنة")]
    Opening,

    [Display(Name = "إقفال السنة")]
    Closing
}

/// <summary>PLAN-71 (P-5): how a year's run ended.</summary>
public enum LeaveYearRunOutcome
{
    [Display(Name = "اكتمل")]
    Completed,

    [Display(Name = "فشل")]
    Failed
}

/// <summary>PLAN-71 (P-7): an adjustment's state.</summary>
public enum LeaveAdjustmentState
{
    [Display(Name = "بانتظار الاعتماد")]
    Pending,

    [Display(Name = "معتمد")]
    Approved,

    [Display(Name = "مرفوض")]
    Rejected
}

/// <summary>PLAN-71 (P-7): an opening file's state.</summary>
public enum LeaveOpeningImportState
{
    /// <summary>The dry run found errors: it can never be applied; a corrected file is a new dry run.</summary>
    [Display(Name = "مرفوض في التشغيل التجريبي")]
    Rejected,

    /// <summary>The dry run found no error: a second person may apply it, with the same file.</summary>
    [Display(Name = "جاهز للتطبيق")]
    Ready,

    [Display(Name = "مطبَّق")]
    Applied
}

/// <summary>PLAN-71 (P-10): what is broken in an approved leave request.</summary>
public enum LeaveIntegrityKind
{
    /// <summary>Approved with no service transaction of its own.</summary>
    [Display(Name = "معتمد بلا معاملة خدمة")]
    NoTransaction,

    /// <summary>Approved, its transaction not completed.</summary>
    [Display(Name = "معاملته غير مكتملة")]
    TransactionNotCompleted,

    /// <summary>Approved, of a type that uses a balance, with no Debit line (its days are not in the ledger).</summary>
    [Display(Name = "لا قيد خصم له في سجل الرصيد")]
    NoDebitLine
}
