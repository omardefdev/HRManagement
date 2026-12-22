using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace Compliance.Domain.Entities;

[Display(Name = "إجراء تأديبي")]
public class DisciplinaryAction : AuditableEntity
{
    [Display(Name = "معرّف الموظف")]
    [Required(ErrorMessage = "معرّف الموظف مطلوب")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "نوع الإجراء")]
    public ActionType ActionType { get; set; }

    [Display(Name = "صادر من")]
    public Guid? IssuedBy { get; set; }

    [Display(Name = "تاريخ الإصدار")]
    public DateTime IssuedAt { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }

    [Display(Name = "حالة الاستئناف")]
    public AppealStatus AppealStatus { get; set; }

    [Display(Name = "الشكوى المصدر")]
    public Guid? ComplaintId { get; set; }

    public virtual Complaint? Complaint { get; set; }

    /// <summary>FUN-004: FILE-002 evidence attachment.</summary>
    public Guid? EvidenceFileId { get; set; }

    // PLAN-46: the approval in HR.Core's engine. None of these is ever bound from a form.

    [Display(Name = "حالة الاعتماد")]
    public DisciplinaryApprovalStatus ApprovalStatus { get; set; }

    /// <summary>The instance of the current submission. Never <c>PendingApproval</c> without it (rule 3).</summary>
    public Guid? WorkflowInstanceId { get; set; }

    /// <summary>The number of the last submission that reached the engine: the key is <c>DisciplinaryAction:{Id}:{SubmissionNo}</c>.</summary>
    public int SubmissionNo { get; set; }

    public Guid? SubmittedBy { get; set; }
    public DateTime? SubmittedAt { get; set; }

    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    [MaxLength(1000)]
    public string? RejectionReason { get; set; }

    /// <summary>When <c>IDisciplinaryActionTaken</c> was staged for payroll. Set once; never published again.</summary>
    public DateTime? OutcomePublishedAt { get; set; }

    /// <summary>An action published to payroll before this plan: approved by the migration, never published again.</summary>
    public bool ApprovedBeforeEngine { get; set; }

    // PLAN-75 (P-4): the closed inquiry the decision rests on (one decision per inquiry). Empty only on decisions made before PLAN-75.

    [Display(Name = "التحقيق")]
    public Guid? InquiryId { get; set; }

    /// <summary>PLAN-75 (P-6): the approval chain of the last submission, chosen by the penalty's type.</summary>
    [MaxLength(64)]
    public string? ApprovalWorkflowCode { get; set; }

    // PLAN-75 (P-7, D-ER-3): the decision's cycle after its approval. None of these is ever bound from a form.

    [Display(Name = "حالة القرار")]
    public DisciplinaryDecisionState DecisionState { get; set; }

    /// <summary>Every approver of the request (the deciders of IWorkflowOutcomeDecided), stored with the approval: none of them decides the appeal.</summary>
    [MaxLength(400)]
    public string? ApprovalDeciders { get; set; }

    /// <summary>Asked for by the maker with its reason, approved with the decision: the effect is published at the approval.</summary>
    public bool ExpeditedExecution { get; set; }

    [MaxLength(1000)]
    public string? ExpeditedReason { get; set; }

    public DateOnly? NotifiedOn { get; set; }

    public DisciplinaryNotificationMethod? NotificationMethod { get; set; }

    /// <summary>D-75-3: the employee refused to receive it; two witnesses are recorded, and the window starts from that day.</summary>
    public bool NotificationRefused { get; set; }

    [MaxLength(200)]
    public string? RefusalWitnessOne { get; set; }

    [MaxLength(200)]
    public string? RefusalWitnessTwo { get; set; }

    /// <summary>The notification's document (or the refusal's record), registered in File.Storage for this decision.</summary>
    public Guid? NotificationFileId { get; set; }

    public Guid? NotifiedBy { get; set; }
    public DateTime? NotificationRecordedAt { get; set; }

    /// <summary>D-75-2: the notification's day plus <c>Discipline:AppealWindowDays</c>, stored at the notification.</summary>
    public DateOnly? AppealDeadline { get; set; }

    public DateTime? FinalAt { get; set; }

    /// <summary>PLAN-75 (P-8): the lighter type an appeal modified the decision to; the effect published at finality carries it.</summary>
    public ActionType? EffectiveActionType { get; set; }

    // PLAN-76 (P-6): the sanction of the published catalogue the decision names, frozen when it is submitted. Only the type's id comes from
    // the form; the version, the snapshot and the four words are the server's. Empty on a decision made before PLAN-76 (untyped).

    [Display(Name = "نوع العقوبة")]
    public Guid? SanctionTypeId { get; set; }

    public Guid? CatalogVersionId { get; set; }

    /// <summary>The type's effect frozen at the last submission (<see cref="Services.SanctionEffectSnapshot"/>); never changed after it.</summary>
    [MaxLength(4000)]
    public string? EffectSnapshotJson { get; set; }

    /// <summary>The substitute's snapshot, frozen on an appeal that modified the decision: the effect that stands.</summary>
    [MaxLength(4000)]
    public string? EffectiveSnapshotJson { get; set; }

    /// <summary>The effect's day (Damascus): the day <c>IDisciplinaryActionTaken</c> was staged.</summary>
    public DateOnly? EffectFrom { get; set; }

    /// <summary>The effect's day plus the snapshot's months until erasure; null when the type is never erased. Nothing is deleted.</summary>
    public DateOnly? ErasureDueOn { get; set; }
}
