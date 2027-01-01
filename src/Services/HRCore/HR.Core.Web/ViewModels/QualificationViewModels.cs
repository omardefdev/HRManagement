using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;



namespace HR.Core.Web.ViewModels;



public class QualificationCreateViewModel

{

    public Guid EmployeeId { get; set; }



    /// <summary>PLAN-85 (P-9): a code of the reference; optional, as before.</summary>
    [Display(Name = "رمز المؤهل")]

    [StringLength(50)]

    [HrReference(CatalogKind.Qualification)]

    public string? QualificationCode { get; set; }



    [Display(Name = "اسم المؤهل")]

    [Required(ErrorMessage = "اسم المؤهل مطلوب")]

    [StringLength(300)]

    public string Title { get; set; } = string.Empty;



    [Display(Name = "الجهة المانحة")]

    [StringLength(300)]

    public string? Provider { get; set; }



    [Display(Name = "تاريخ الإتمام")]

    [DataType(DataType.Date)]

    public DateTime? CompletionDate { get; set; }



    [Display(Name = "ملف الشهادة")]

    public Guid? FileId { get; set; }



    public string? EmployeeName { get; set; }



    public string ReturnTo { get; set; } = "index";

}



public class QualificationEditViewModel : QualificationCreateViewModel

{

    public Guid Id { get; set; }



    /// <summary>PLAN-85 (P-9): the training system wrote this row, and its code is the course's id: the form shows the title and takes no code.</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]

    public bool FromCourse { get; set; }

}

