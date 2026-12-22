using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;

namespace Compliance.Web.Models;

/// <summary>PLAN-75 (P-7, D-75-3): the notification of an approved decision. The deadline and the state are the server's.</summary>
public sealed class DisciplinaryNotificationInput
{
    [Display(Name = "تاريخ التبليغ")]
    [Required(ErrorMessage = "تاريخ التبليغ مطلوب")]
    public DateOnly? NotifiedOn { get; set; }

    [Display(Name = "طريقة التبليغ")]
    public DisciplinaryNotificationMethod? Method { get; set; }

    /// <summary>False: the employee acknowledged it. True: he refused to receive it, recorded with two witnesses.</summary>
    [Display(Name = "امتنع عن الاستلام")]
    public bool Refused { get; set; }

    [Display(Name = "الشاهد الأول")]
    [StringLength(200, ErrorMessage = "اسم الشاهد 200 حرف على الأكثر")]
    public string? WitnessOne { get; set; }

    [Display(Name = "الشاهد الثاني")]
    [StringLength(200, ErrorMessage = "اسم الشاهد 200 حرف على الأكثر")]
    public string? WitnessTwo { get; set; }

    [Display(Name = "وثيقة التبليغ أو محضر الامتناع")]
    public Guid? DocumentFileId { get; set; }
}

/// <summary>PLAN-75 (P-8): an appeal recorded by compliance for the employee (or his representative, with the proof of the mandate).</summary>
public sealed class DisciplinaryAppealInput
{
    [Display(Name = "المستأنِف")]
    public AppealAppellant Appellant { get; set; }

    [Display(Name = "اسم الوكيل")]
    [StringLength(200, ErrorMessage = "اسم الوكيل 200 حرف على الأكثر")]
    public string? RepresentativeName { get; set; }

    [Display(Name = "وثيقة الوكالة")]
    public Guid? RepresentationProofFileId { get; set; }

    [Display(Name = "أسباب الاستئناف")]
    [Required(ErrorMessage = "أسباب الاستئناف مطلوبة")]
    [StringLength(2000, ErrorMessage = "أسباب الاستئناف 2000 حرف على الأكثر")]
    public string? Grounds { get; set; }
}

/// <summary>PLAN-75 (P-8): the authority's decision of an appeal.</summary>
public sealed class DisciplinaryAppealDecisionInput
{
    [Display(Name = "نتيجة الاستئناف")]
    public AppealOutcome? Outcome { get; set; }

    [Display(Name = "الجزاء البديل الأخف")]
    public ActionType? SubstituteType { get; set; }

    /// <summary>PLAN-76 (P-6): for a typed decision, a lower-ranked type of its own catalogue version.</summary>
    [Display(Name = "العقوبة البديلة الأخف")]
    public Guid? SubstituteSanctionTypeId { get; set; }

    [Display(Name = "تعليل القرار")]
    [Required(ErrorMessage = "تعليل قرار الاستئناف مطلوب")]
    [StringLength(2000, ErrorMessage = "التعليل 2000 حرف على الأكثر")]
    public string? Reasoning { get; set; }
}
