using HRManagement.SharedKernel.Input;
using System.ComponentModel.DataAnnotations;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Services;

namespace HR.Training.Web.Models;

// PLAN-80 (P-4): what each form of HR.Training may change. No model carries a record's id, its agency, an actor, a status, an approval,
// a decision, an archive mark or a certificate's field: those are the server's (TrainingActor, the actions' own rules).

/// <summary>A classroom course's catalogue fields and its pass mark.</summary>
public class TrainingCourseInput
{
    [Required(ErrorMessage = "كود الدورة مطلوب")]
    [Display(Name = "كود الدورة")]
    [StringLength(50)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "اسم الدورة بالعربي مطلوب")]
    [Display(Name = "الاسم بالعربي")]
    [StringLength(200)]
    public string? TitleAr { get; set; }

    [Display(Name = "الاسم بالإنكليزي")]
    [StringLength(200)]
    public string? TitleEn { get; set; }

    [Display(Name = "الوصف")]
    [StringLength(4000)]
    public string? Description { get; set; }

    [Display(Name = "المدة بالأيام")]
    [Range(0, 3650, ErrorMessage = "المدة بين 0 و3650 يوماً")]
    public int DurationDays { get; set; } = 1;

    [Display(Name = "مقدم التدريب")]
    public Guid? ProviderId { get; set; }

    /// <summary>PLAN-80 (P-8): empty for the default mark (60).</summary>
    [Display(Name = "درجة النجاح (من 100)")]
    [Range(0, 100, ErrorMessage = "درجة النجاح بين 0 و100")]
    public int? PassMark { get; set; }

    public static TrainingCourseInput From(TrainingCourse c) => new()
    {
        PassMark = c.PassMark,
        Code = c.Code,
        TitleAr = c.TitleAr,
        TitleEn = c.TitleEn,
        Description = c.Description,
        DurationDays = c.DurationDays,
        ProviderId = c.ProviderId,
    };

    public void ApplyTo(TrainingCourse c)
    {
        c.Code = Code!.Trim();
        c.TitleAr = TitleAr!.Trim();
        c.TitleEn = TitleEn;
        c.Description = Description;
        c.DurationDays = DurationDays;
        c.ProviderId = ProviderId;
        c.PassMark = PassMark;
    }
}

/// <summary>An e-learning course's catalogue fields. Publishing is the approver's own act (TogglePublish), never a field of this form.</summary>
public class ELearningCourseInput
{
    [Required(ErrorMessage = "كود الدورة مطلوب")]
    [Display(Name = "كود الدورة")]
    [StringLength(50)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "اسم الدورة مطلوب")]
    [Display(Name = "اسم الدورة")]
    [StringLength(200)]
    public string? TitleAr { get; set; }

    [Display(Name = "الوصف")]
    [StringLength(4000)]
    public string? Description { get; set; }

    [Display(Name = "التصنيف")]
    [StringLength(100)]
    public string? Category { get; set; }

    [Display(Name = "الساعات التقديرية")]
    [Range(0, 1000)]
    public int EstimatedHours { get; set; }

    public static ELearningCourseInput From(ELearningCourse c) => new()
    {
        Code = c.Code,
        TitleAr = c.TitleAr,
        Description = c.Description,
        Category = c.Category,
        EstimatedHours = c.EstimatedHours,
    };

    public void ApplyTo(ELearningCourse c)
    {
        c.Code = Code!.Trim();
        c.TitleAr = TitleAr!.Trim();
        c.Description = Description;
        c.Category = Category;
        c.EstimatedHours = EstimatedHours;
    }
}

/// <summary>A training provider's fields.</summary>
public class TrainingProviderInput
{
    [Required(ErrorMessage = "اسم المزود مطلوب")]
    [Display(Name = "الاسم")]
    [StringLength(200)]
    public string? Name { get; set; }

    [Display(Name = "معلومات الاتصال")]
    [StringLength(4000)]
    public string? ContactInfo { get; set; }

    [Display(Name = "الدولة")]
    [StringLength(100)]
    public string? Country { get; set; }

    public static TrainingProviderInput From(TrainingProvider p) => new() { Name = p.Name, ContactInfo = p.ContactInfo, Country = p.Country };

    public void ApplyTo(TrainingProvider p)
    {
        p.Name = Name!.Trim();
        p.ContactInfo = ContactInfo;
        p.Country = Country;
    }
}

/// <summary>A qualification code's fields; its required courses are courses of the catalogue, none archived.</summary>
public class QualificationCodeInput
{
    [Required(ErrorMessage = "الكود مطلوب")]
    [Display(Name = "الكود")]
    [StringLength(50)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "الاسم بالعربي مطلوب")]
    [Display(Name = "الاسم بالعربي")]
    [StringLength(200)]
    public string? TitleAr { get; set; }

    [Display(Name = "الاسم بالإنكليزي")]
    [StringLength(200)]
    public string? TitleEn { get; set; }

    [Display(Name = "الدورات المطلوبة")]
    public List<Guid> RequiredCourseIds { get; set; } = [];

    public static QualificationCodeInput From(QualificationCode q) => new()
    {
        Code = q.Code,
        TitleAr = q.TitleAr,
        TitleEn = q.TitleEn,
        RequiredCourseIds = [.. TrainingCourseList.Read(q.RequiredCourses)],
    };

    public void ApplyTo(QualificationCode q)
    {
        q.Code = Code!.Trim();
        q.TitleAr = TitleAr!.Trim();
        q.TitleEn = TitleEn;
        q.RequiredCourses = TrainingCourseList.Write(RequiredCourseIds, q.RequiredCourses);
    }
}

/// <summary>A training plan's year, unit and planned courses. Who prepared it is the session's; its approval is the approver's act.</summary>
public class TrainingPlanInput
{
    [Required(ErrorMessage = "السنة مطلوبة")]
    [Display(Name = "السنة")]
    [Range(2000, 2100, ErrorMessage = "السنة بين 2000 و2100")]
    public int? Year { get; set; }

    [Display(Name = "الوحدة التنظيمية")]
    public Guid? OrgUnitId { get; set; }

    [Display(Name = "الدورات المخطط لها")]
    public List<Guid> PlannedCourseIds { get; set; } = [];

    public static TrainingPlanInput From(TrainingPlan p) => new()
    {
        Year = p.Year,
        OrgUnitId = p.OrgUnitId,
        PlannedCourseIds = [.. TrainingCourseList.Read(p.PlannedCourses)],
    };

    public void ApplyTo(TrainingPlan p)
    {
        p.Year = Year!.Value;
        p.OrgUnitId = OrgUnitId;
        p.PlannedCourses = TrainingCourseList.Write(PlannedCourseIds, p.PlannedCourses);
    }
}

/// <summary>A nomination: the employee, the course, and the plan it belongs to. Who nominated is the session's.</summary>
public class TrainingNominationInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Required(ErrorMessage = "الدورة مطلوبة")]
    [Display(Name = "الدورة")]
    public Guid? CourseId { get; set; }

    [Display(Name = "خطة التدريب")]
    public Guid? TrainingPlanId { get; set; }
}

/// <summary>PLAN-80 (P-5, D-80-1): the approver's direct enrollment — the employee, the course and the written reason.</summary>
public class DirectEnrollmentInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Required(ErrorMessage = "الدورة مطلوبة")]
    [Display(Name = "الدورة")]
    public Guid? CourseId { get; set; }

    /// <summary>Required by <c>TrainingEnrollmentService</c>, which refuses an empty one with its message.</summary>
    [Display(Name = "سبب التسجيل المباشر")]
    [StringLength(1000)]
    public string? Reason { get; set; }
}

/// <summary>PLAN-80 (P-6): the approver's administrative decision on a reviewed mission — its number and its day.</summary>
public class MissionDecisionInput
{
    [Display(Name = "رقم القرار الإداري")]
    [StringLength(100)]
    public string? DecisionNumber { get; set; }

    [Display(Name = "تاريخ القرار الإداري")]
    public DateOnly? DecisionDate { get; set; }
}

/// <summary>A mission's fields while it is proposed. Its status, review and decision are the server's.</summary>
public class MissionFileInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Required(ErrorMessage = "الوجهة مطلوبة")]
    [Display(Name = "الوجهة")]
    [StringLength(200)]
    public string? Destination { get; set; }

    [Required(ErrorMessage = "تاريخ البداية مطلوب")]
    [Display(Name = "تاريخ البداية")]
    public DateOnly? StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "الغرض")]
    [StringLength(2000)]
    public string? Purpose { get; set; }

    [Display(Name = "الجهة الراعية")]
    [StringLength(200)]
    public string? Sponsor { get; set; }

    [Display(Name = "المستندات")]
    [StringLength(4000)]
    public string? Documents { get; set; }

    public static MissionFileInput From(MissionFile m) => new()
    {
        EmployeeId = m.EmployeeId,
        Destination = m.Destination,
        StartDate = m.StartDate,
        EndDate = m.EndDate,
        Purpose = m.Purpose,
        Sponsor = m.Sponsor,
        Documents = m.Documents,
    };

    public void ApplyTo(MissionFile m)
    {
        m.EmployeeId = EmployeeId!.Value;
        m.Destination = Destination!.Trim();
        m.StartDate = StartDate!.Value;
        m.EndDate = EndDate;
        m.Purpose = Purpose;
        m.Sponsor = Sponsor;
        m.Documents = string.IsNullOrWhiteSpace(Documents) ? null : Documents;
    }
}
