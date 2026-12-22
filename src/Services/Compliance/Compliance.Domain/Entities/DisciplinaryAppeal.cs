using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace Compliance.Domain.Entities;

/// <summary>
/// PLAN-75 (P-8, G-ER-07): the appeal of a notified decision, one per decision. Recorded by a compliance user for the employee inside the
/// window (his own channel is ER-E, wave 3), and decided by a holder of <c>er-decision-authority</c> who took no part in the decision, with
/// a structured outcome and its reasoning. None of these fields is ever bound from a form.
/// </summary>
[Display(Name = "استئناف قرار تأديبي")]
public class DisciplinaryAppeal : AuditableEntity
{
    public Guid DisciplinaryActionId { get; set; }

    public Guid EmployeeId { get; set; }

    public AppealAppellant Appellant { get; set; }

    [MaxLength(200)]
    public string? RepresentativeName { get; set; }

    /// <summary>The proof of the representative's mandate, registered in File.Storage for this appeal.</summary>
    public Guid? RepresentationProofFileId { get; set; }

    [MaxLength(2000)]
    [AuditRedact]
    public string Grounds { get; set; } = string.Empty;

    public Guid? RecordedBy { get; set; }
    public DateTime RecordedAt { get; set; }

    /// <summary>An appeal pending before PLAN-75 (the old flag), recorded by the new decision so it can be decided.</summary>
    public bool RecordedForAnOldDecision { get; set; }

    public AppealOutcome? Outcome { get; set; }

    /// <summary>The lighter type of a modified decision.</summary>
    public ActionType? SubstituteType { get; set; }

    /// <summary>PLAN-76 (P-6): for a typed decision, the lower-ranked type of the same catalogue version an appeal modified it to.</summary>
    public Guid? SubstituteSanctionTypeId { get; set; }

    [MaxLength(2000)]
    [AuditRedact]
    public string? Reasoning { get; set; }

    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    /// <summary>Whether the decision's effect had been published before the appeal's decision (an expedited or an old decision).</summary>
    public bool EffectPublishedBefore { get; set; }
}
