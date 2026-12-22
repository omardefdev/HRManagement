using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace Compliance.Domain.Entities;

/// <summary>
/// PLAN-76 (P-4, G-ER-04, D-ER-1): one version of an agency's ladder of sanctions for one service regime. Edited, reviewed, certified by
/// three different people (<see cref="Services.SanctionCatalogRules"/>), then published; one published version per agency and regime, and
/// publishing supersedes the one before it in the same save. A published version is never edited: a change is a new draft. A lab version
/// is seeded already published by the demo's and acceptance's seed profiles only, and says so on every page. None of these fields is ever
/// bound from a form.
/// </summary>
[Display(Name = "سلّم العقوبات")]
public class DisciplinaryCatalogVersion : AuditableEntity
{
    /// <summary>The <c>legal_regime_id</c> of the SYR-003 pack this version is for.</summary>
    [MaxLength(64)]
    public string LegalRegimeId { get; set; } = string.Empty;

    /// <summary>1, 2, … within the agency and the regime.</summary>
    public int Number { get; set; }

    /// <summary>D-76-2: the monthly cap of all the employee's disciplinary deductions, a percent of his base.</summary>
    public decimal MonthlyDeductionCapPercent { get; set; }

    /// <summary>Seeded by the demo's or acceptance's profile: «مختبري — ليست قيماً قانونية».</summary>
    public bool IsLab { get; set; }

    public CatalogVersionState State { get; set; }

    /// <summary>Everyone who edited the version (a comma-separated list of user ids): none of them reviews, certifies or publishes it.</summary>
    [MaxLength(400)]
    public string? Editors { get; set; }

    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Guid? CertifiedBy { get; set; }
    public DateTime? CertifiedAt { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? SupersededAt { get; set; }

    public ICollection<DisciplinarySanctionType> Types { get; set; } = new List<DisciplinarySanctionType>();
}
