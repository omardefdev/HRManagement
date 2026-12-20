using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>
/// PLAN-75 (P-7, D-ER-3): the decision's cycle after its approval. <see cref="DisciplinaryApprovalStatus"/> stays the engine's part. An
/// expedited decision is executed before it is final, so execution is not a state: <c>OutcomePublishedAt</c> says when the effect was
/// published. A decision approved before PLAN-75 keeps <see cref="None"/> and is never read by the finality job.
/// </summary>
public enum DisciplinaryDecisionState
{
    [Display(Name = "قبل الاعتماد")]
    None = 0,
    [Display(Name = "بانتظار التبليغ")]
    AwaitingNotification = 1,
    [Display(Name = "مُبلَّغ — مهلة الاستئناف جارية")]
    Notified = 2,
    [Display(Name = "مُستأنَف")]
    Appealed = 3,
    [Display(Name = "نهائي")]
    Final = 4,
    [Display(Name = "ملغى بالاستئناف")]
    Annulled = 5
}
