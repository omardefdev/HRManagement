using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>PLAN-76 (P-4): a catalogue version's life — edited, reviewed, certified by three different people, then published once.</summary>
public enum CatalogVersionState
{
    [Display(Name = "مسودة")]
    Draft = 0,
    [Display(Name = "مُراجَعة")]
    Reviewed = 1,
    [Display(Name = "مُصادَق عليها")]
    Certified = 2,
    [Display(Name = "منشورة")]
    Published = 3,
    [Display(Name = "مستبدلة")]
    Superseded = 4
}

/// <summary>PLAN-76 (P-4, P-6): a sanction's category, which chooses the decision's approval chain.</summary>
public enum SanctionCategory
{
    [Display(Name = "عقوبة خفيفة")]
    Minor = 0,
    [Display(Name = "عقوبة شديدة")]
    Major = 1,
    [Display(Name = "تسريح")]
    Dismissal = 2
}
