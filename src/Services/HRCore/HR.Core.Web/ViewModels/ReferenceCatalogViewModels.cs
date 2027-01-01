using HRManagement.SharedKernel.Input;
using System.ComponentModel.DataAnnotations;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Services.MasterData;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Core.Web.ViewModels;

public sealed class ReferenceCatalogIndexViewModel : SearchFilterBase
{
    public CatalogKind Kind { get; set; } = CatalogKind.Grade;
    public bool? IsActive { get; set; }
    public IReadOnlyList<ReferenceCatalogListItem> Items { get; set; } = [];
    public bool CanWrite { get; set; }

    /// <summary>PLAN-84: who passes HrCoreWrite, the create form's policy (the card's «إضافة رمز»).</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool CanAddCode { get; set; }

    /// <summary>PLAN-84 (P-4): the grade codes in use (active jobs, funded positions) that the establishment's check refuses.</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IReadOnlyList<HR.Core.Infrastructure.Services.Establishment.UnreferencedGradeCode> UnreferencedGrades { get; set; } = [];

    /// <summary>PLAN-85 (P-9): the qualification codes in use (employees, requisitions) that the reference does not hold.</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IReadOnlyList<HR.Core.Infrastructure.Services.Establishment.UnreferencedQualificationCode> UnreferencedQualifications { get; set; } = [];

    public string KindLabel => ReferenceCatalogKinds.Plural(Kind);
}

/// <summary>PLAN-85 (P-9): the kinds the reference's page manages — every kind a form takes a code of — and their Arabic names.</summary>
public static class ReferenceCatalogKinds
{
    public static readonly IReadOnlyList<CatalogKind> Managed =
        [CatalogKind.Grade, CatalogKind.JobClassification, CatalogKind.Qualification, CatalogKind.Currency];

    public static string Plural(CatalogKind kind) => kind switch
    {
        CatalogKind.Grade => "الدرجات",
        CatalogKind.JobClassification => "التصنيفات الوظيفية",
        CatalogKind.Qualification => "المؤهلات",
        CatalogKind.Currency => "العملات",
        _ => kind.ToString()
    };

    public static string Singular(CatalogKind kind) => kind switch
    {
        CatalogKind.Grade => "الدرجة",
        CatalogKind.JobClassification => "التصنيف الوظيفي",
        CatalogKind.Qualification => "المؤهل",
        CatalogKind.Currency => "العملة",
        _ => kind.ToString()
    };

    /// <summary>What a code of the kind looks like, for the create form.</summary>
    public static string Example(CatalogKind kind) => kind switch
    {
        CatalogKind.Grade => "مثل GR-16",
        CatalogKind.JobClassification => "مثل JC-HR",
        CatalogKind.Qualification => "مثل BACH",
        CatalogKind.Currency => "مثل EUR",
        _ => string.Empty
    };
}

public class ReferenceCatalogFormViewModel
{
    public CatalogKind Kind { get; set; } = CatalogKind.Grade;

    [Required(ErrorMessage = "الرمز مطلوب")]
    [StringLength(50)]
    [Display(Name = "الرمز")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "الاسم بالعربية مطلوب")]
    [StringLength(300)]
    [Display(Name = "الاسم بالعربية")]
    public string NameAr { get; set; } = string.Empty;

    [StringLength(300)]
    [Display(Name = "الاسم بالإنجليزية")]
    public string? NameEn { get; set; }

    [Display(Name = "صالح من")]
    [DataType(DataType.Date)]
    public DateTime? ValidFrom { get; set; }

    [Display(Name = "صالح حتى")]
    [DataType(DataType.Date)]
    [HrDateNotBefore(nameof(ValidFrom))]
    public DateTime? ValidTo { get; set; }

    public string KindLabel => ReferenceCatalogKinds.Singular(Kind);
}

public sealed class ReferenceCatalogEditViewModel : ReferenceCatalogFormViewModel
{
    public Guid Id { get; set; }
    public bool IsReadOnly { get; set; }
}

public sealed class ReferenceCatalogDetailsViewModel
{
    public ReferenceCatalogEntry Entry { get; set; } = null!;
    public bool IsPlatformOwned { get; set; }
    public bool CanMutate { get; set; }
    public IReadOnlyList<ReferenceImpactAnalyzer.ImpactResult> Impact { get; set; } = [];
}
