namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-76 (P-6, REL-004): a disciplinary sanction's effect as Compliance froze it when the decision was submitted (or an appeal modified it):
/// the sanction's code, Arabic name, rank and category (<c>Minor</c>, <c>Major</c>, <c>Dismissal</c>), its legal source (an id of the SYR-001
/// register) and article, the lab mark («مختبري — ليست قيماً قانونية»), its parameters — each optional — and the catalogue's monthly cap of
/// deduction penalties (a percent of the base). Nested in <see cref="IDisciplinaryActionTaken.Effect"/> and
/// <see cref="IDisciplinaryAppealDecided.StandingEffect"/>, as <see cref="WorkflowStepDecisionDto"/> is in <see cref="IWorkflowOutcomeDecided"/>.
/// It carries no free text of the decision.
/// </summary>
public sealed record DisciplinaryEffectDto(
    string Code,
    string NameAr,
    int Rank,
    string Category,
    string LegalSourceId,
    string Article,
    bool IsLab,
    decimal? DeductionPercent,
    int? DeductionMonths,
    int? SuspensionDays,
    decimal? SuspensionPayPercent,
    int? PromotionBlockMonths,
    int? RaiseBlockMonths,
    int? ErasureMonths,
    decimal MonthlyCapPercent);
