using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace Compliance.Domain.Entities;

/// <summary>
/// PLAN-76 (P-4): a row of a catalogue version — a sanction with its rank on the ladder (1 the lightest), its category, its legal source
/// (an id of the legislation register) and article, the STR-002 exception it rests on if any, and the parameters of its effect, each
/// optional. The raise's block is stored for PAY-E and applied nowhere yet. A type's rules are <see cref="Services.SanctionCatalogRules"/>.
/// </summary>
[Display(Name = "نوع عقوبة")]
public class DisciplinarySanctionType : AuditableEntity
{
    public Guid CatalogVersionId { get; set; }

    [MaxLength(32)]
    public string Code { get; set; } = string.Empty;

    public int Rank { get; set; }

    [MaxLength(200)]
    public string NameAr { get; set; } = string.Empty;

    public SanctionCategory Category { get; set; }

    [MaxLength(64)]
    public string LegalSourceId { get; set; } = string.Empty;

    [MaxLength(64)]
    public string Article { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? Str002ExceptionId { get; set; }

    /// <summary>D-76-2: a percent of the base, one installment a month for <see cref="DeductionMonths"/>.</summary>
    public decimal? DeductionPercent { get; set; }

    public int? DeductionMonths { get; set; }

    /// <summary>D-76-3: calendar days from the effect's day.</summary>
    public int? SuspensionDays { get; set; }

    /// <summary>D-76-3: the percent of pay kept during the suspension (0: none).</summary>
    public decimal? SuspensionPayPercent { get; set; }

    public int? PromotionBlockMonths { get; set; }

    /// <summary>Stored for PAY-E; no calculation reads it yet.</summary>
    public int? RaiseBlockMonths { get; set; }

    /// <summary>After these months from the effect's day the sanction no longer counts; null: never erased.</summary>
    public int? ErasureMonths { get; set; }

    public DisciplinaryCatalogVersion? CatalogVersion { get; set; }
}
