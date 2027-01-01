using System.ComponentModel.DataAnnotations;

namespace Dev.Analytics.Web.Models;

/// <summary>PLAN-85 (P-7): what a dashboard's form takes. Its owner is who made it: the creation writes his login's id, and no form asks for it.</summary>
public sealed class DashboardInput
{
    [Display(Name = "الاسم")]
    [Required(ErrorMessage = "الاسم مطلوب")]
    public string? Name { get; set; }

    [Display(Name = "الأدوات")]
    public string? Widgets { get; set; }
}
