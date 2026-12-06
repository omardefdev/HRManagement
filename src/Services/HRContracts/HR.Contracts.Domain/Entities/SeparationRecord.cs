using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// A separation (end of service). PLAN-60 (G-SEP-04): the record has an explicit state on the server. Its status, and every field a
/// transition writes, change only through <see cref="Services.SeparationWorkflowRules"/>: their setters are internal to the domain.
/// </summary>
[Display(Name = "سجل إنهاء الخدمة")]
public class SeparationRecord : AuditableEntity
{
    [Display(Name = "الموظف")]
    [Required]
    public Guid EmployeeId { get; set; }

    [Display(Name = "العقد")]
    [ForeignKey(nameof(Contract))]
    public Guid? ContractId { get; set; }

    [Display(Name = "نوع الإنهاء")]
    public SeparationType SeparationType { get; set; }

    [Display(Name = "تاريخ النفاذ")]
    [Required]
    public DateOnly EffectiveDate { get; set; }

    [Display(Name = "السبب")]
    public string? Reason { get; set; }

    /// <summary>History only (PLAN-60): before the engine it held the creator. No code writes it any more.</summary>
    [Display(Name = "المعتمد (سجل قديم)")]
    public Guid? ApprovedBy { get; private set; }

    [Display(Name = "المستندات")]
    public string? Documents { get; set; }

    /// <summary>
    /// The parties were told (the saga started). PLAN-60: derived from <see cref="Status"/> — true from <see cref="SeparationStatus.Executing"/>
    /// on. The column stays for the readers that use it.
    /// </summary>
    public bool SeparationEventPublished { get; internal set; }

    /// <summary>SYR-009: snapshot of HRCore service regime at separation submit.</summary>
    [MaxLength(50)]
    public string? SourceLegalRegimeId { get; set; }

    /// <summary>SYR-009: mapped payroll regime code for EOS bridge.</summary>
    [MaxLength(32)]
    public string? PayrollRegimeCode { get; set; }

    /// <summary>
    /// PLAN-64 (§1): the service snapshot the execution takes in its one save and the settlement counts from — the start of the counted
    /// service (HR.Core's service record: the current episode's start, else the earlier of the hire date and the first employment record),
    /// the interruption days, the leave balance prorated to the effective date with one previous year's remaining, and its basis. Null
    /// on a record executed before this release. Never changed after the execution.
    /// </summary>
    public DateOnly? ServiceStartDate { get; set; }

    public int? ServiceInterruptionDays { get; set; }

    public decimal? LeaveDaysBalance { get; set; }

    [MaxLength(MaxSnapshotTextLength)]
    public string? LeaveBalanceBasis { get; set; }

    /// <summary>PLAN-64 (§1): HR.Core's service record at the execution, in one line of Arabic.</summary>
    [MaxLength(MaxSnapshotTextLength)]
    public string? ServiceRecordSummary { get; set; }

    public const int MaxSnapshotTextLength = 1000;

    /// <summary>FUN-002: soft-cancel — history retained (no hard delete). PLAN-60: true exactly when the status is Cancelled.</summary>
    public bool IsCancelled { get; internal set; }

    public DateTime? CancelledAt { get; internal set; }

    [MaxLength(500)]
    public string? CancellationReason { get; internal set; }

    // ── PLAN-60 (§1): the state machine.

    [Display(Name = "الحالة")]
    public SeparationStatus Status { get; internal set; } = SeparationStatus.Draft;

    /// <summary>The HR.Core approval instance of the current (or last) submission.</summary>
    public Guid? WorkflowInstanceId { get; internal set; }

    [MaxLength(64)]
    public string? WorkflowCode { get; internal set; }

    /// <summary>The submission's number: the idempotency key is <c>SeparationRecord:{Id}:{SubmissionNo}</c>.</summary>
    public int SubmissionNo { get; set; }

    public Guid? SubmittedBy { get; internal set; }

    public DateTime? SubmittedAt { get; internal set; }

    public Guid? DecidedBy { get; internal set; }

    public DateTime? DecidedAt { get; internal set; }

    [MaxLength(1000)]
    public string? RejectionReason { get; internal set; }

    /// <summary>The numbered administrative decision (<c>DEC-SEP-YYYY-#####</c>).</summary>
    public Guid? DecisionId { get; set; }

    public Guid? ExecutedBy { get; internal set; }

    public DateTime? ExecutedAt { get; internal set; }

    public DateTime? CompletedAt { get; internal set; }

    /// <summary>
    /// PLAN-63 (P-5): set when this release's execution starts the saga (its parties mark what they change). A record executed before
    /// (false) is never cancelled by the compensation: «فصل سابق لـ PLAN-63 — تعويض يدوي».
    /// </summary>
    public bool CompensatesByMarker { get; internal set; }

    /// <summary>PLAN-63 (§2): who cancelled the execution (the record went to Compensating), and when.</summary>
    public Guid? CompensationRequestedBy { get; internal set; }

    public DateTime? CompensationRequestedAt { get; internal set; }

    /// <summary>
    /// PLAN-63 (P-4): HR.Core could not apply the completed separation (its status refused the transition): a person's intervention is
    /// open, the record stays Completed, and its page shows the issue. Cleared when the intervention is resolved.
    /// </summary>
    public bool PostCompletionIssue { get; set; }

    /// <summary>
    /// PLAN-60 (P-5, rule 3): a record written before the state machine that the backfill set to Draft. The list shows «سجل قديم — يتطلب
    /// اعتماداً» until its first submission.
    /// </summary>
    public bool IsLegacyDraft { get; internal set; }

    // ── PLAN-61 (§1, §3-§5): the source and the evidence.

    /// <summary>Where the record came from; set once, at its creation (a form is <see cref="SeparationSourceKind.Manual"/>).</summary>
    [Display(Name = "المصدر")]
    public SeparationSourceKind SourceKind { get; init; } = SeparationSourceKind.Manual;

    /// <summary>The source's own id (a disciplinary action, a committee report, a case): one record per source.</summary>
    public Guid? SourceEntityId { get; init; }

    /// <summary>The source's reference as it names it (<c>DisciplinaryAction:{id}</c>, a judgment's number).</summary>
    [MaxLength(200)]
    [Display(Name = "مرجع المصدر")]
    public string? SourceReference { get; init; }

    /// <summary>The type's evidence (rule 4): a letter's, a decision's, a judgment's or a report's reference; a death certificate's number.</summary>
    [MaxLength(200)]
    [Display(Name = "مرجع الدليل")]
    public string? EvidenceReference { get; set; }

    /// <summary>The evidence's date: for a death, the death's date, which is the effective date.</summary>
    [Display(Name = "تاريخ الدليل")]
    public DateOnly? EvidenceDate { get; set; }

    /// <summary>An optional FileStorage reference to the evidence's scan.</summary>
    public Guid? EvidenceFileId { get; set; }

    /// <summary>Why the effective date is shorter than the type's notice (20 characters or more); the record then takes the sensitive chain.</summary>
    [MaxLength(1000)]
    [Display(Name = "سبب استثناء مهلة الإشعار")]
    public string? NoticeExceptionReason { get; set; }

    /// <summary>The legal status of the type's rule when it was last checked (<c>Certified</c>, <c>ApprovedInterim</c>).</summary>
    [MaxLength(32)]
    public string? LegalRuleStatus { get; set; }

    /// <summary>A disciplinary source's finality, confirmed in writing by the submitter, with its reference and date.</summary>
    [MaxLength(1000)]
    [Display(Name = "إقرار نهائية القرار")]
    public string? SourceFinalityConfirmation { get; set; }

    /// <summary>
    /// Inbound references that met this open record (rule 2 of §3): one line each, appended by <see cref="AppendLaterSourceReference"/>,
    /// never written by a form.
    /// </summary>
    public string? LaterSourceReferences { get; private set; }

    public void AppendLaterSourceReference(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;
        var clean = CleanSourceLine(line);
        LaterSourceReferences = string.IsNullOrEmpty(LaterSourceReferences) ? clean : LaterSourceReferences + "\n" + clean;
    }

    /// <summary>One line as <see cref="LaterSourceReferences"/> stores it: no line breaks inside it.</summary>
    public static string CleanSourceLine(string line) => line.Replace('\r', ' ').Replace('\n', ' ').Trim();

    /// <summary>Whether this exact line (cleaned as stored) is already recorded: a redelivery appends nothing.</summary>
    public bool HasLaterSourceReference(string line) =>
        LaterSourceReferences?.Split('\n').Contains(CleanSourceLine(line), StringComparer.Ordinal) == true;

    // ── PLAN-62 (§3): the clearance («براءة الذمة»), apart from the status — the record completes on its date with it open (D-SEP-5).

    [Display(Name = "براءة الذمة")]
    public SeparationClearanceStatus ClearanceStatus { get; set; } = SeparationClearanceStatus.NotStarted;

    /// <summary>The clearance services that reported (comma-separated party names: Admin.Logistics, IT.Infra).</summary>
    [MaxLength(128)]
    public string? ClearanceReportedServices { get; set; }

    public Contract? Contract { get; set; }

    public AdministrativeDecision? Decision { get; set; }
}
