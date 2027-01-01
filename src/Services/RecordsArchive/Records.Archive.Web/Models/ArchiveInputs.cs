using HRManagement.SharedKernel.Input;
using System.ComponentModel.DataAnnotations;
using HRManagement.ServiceDefaults;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Web.Models;

// PLAN-81 (P-10, G-ARC-04): what each form may say. No model carries a record's id, a source, a hold, a disposal, a size or a checksum; an
// edit carries neither the employee nor the item: a file, a loan and an index entry belong to their item and stay there.

/// <summary>An item's title, reference, class, place and format.</summary>
public class ArchiveItemInput
{
    [Required(ErrorMessage = "العنوان مطلوب")]
    [StringLength(500, ErrorMessage = "العنوان أطول من 500 حرف")]
    [Display(Name = "العنوان")]
    public string? Title { get; set; }

    [StringLength(100, ErrorMessage = "المرجع أطول من 100 حرف")]
    [Display(Name = "رقم المرجع")]
    public string? ReferenceNumber { get; set; }

    [Required(ErrorMessage = "التصنيف مطلوب")]
    [Display(Name = "التصنيف")]
    public Guid? ClassificationId { get; set; }

    [StringLength(500, ErrorMessage = "مكان التخزين أطول من 500 حرف")]
    [Display(Name = "مكان التخزين")]
    public string? StorageLocation { get; set; }

    [Required(ErrorMessage = "النوع مطلوب")]
    [EnumDataType(typeof(ArchiveFormat), ErrorMessage = "اختر النوع من القائمة")]
    [Display(Name = "النوع")]
    public ArchiveFormat? Format { get; set; }

    public static ArchiveItemInput From(ArchiveItem item) => new()
    {
        Title = item.Title,
        ReferenceNumber = item.ReferenceNumber,
        ClassificationId = item.ClassificationId,
        StorageLocation = item.StorageLocation,
        Format = item.Format
    };

    public virtual ArchiveItemDetails ToDetails() => new(Title!, ReferenceNumber, ClassificationId, StorageLocation, Format!.Value);
}

/// <summary>A new item: also whose it is. An empty reference takes the next number.</summary>
public class ArchiveItemCreateInput : ArchiveItemInput
{
    [NotOrgScopeKey("checked by the action: an employee the archive has not met is asked for first (P-6), then judged by his unit")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    public override ArchiveItemDetails ToDetails() => base.ToDetails() with { EmployeeId = EmployeeId };
}

/// <summary>A class of documents and its retention.</summary>
public class DocumentClassificationInput
{
    [Required(ErrorMessage = "الرمز مطلوب")]
    [StringLength(100, ErrorMessage = "الرمز أطول من 100 حرف")]
    [Display(Name = "الرمز")]
    public string? Code { get; set; }

    [Required(ErrorMessage = "الاسم بالعربي مطلوب")]
    [StringLength(200, ErrorMessage = "الاسم أطول من 200 حرف")]
    [Display(Name = "الاسم بالعربي")]
    public string? NameAr { get; set; }

    [StringLength(200, ErrorMessage = "الاسم أطول من 200 حرف")]
    [Display(Name = "الاسم بالإنكليزي")]
    public string? NameEn { get; set; }

    [Range(1, 200, ErrorMessage = "سنوات الاحتفاظ بين 1 و200")]
    [Display(Name = "سنوات الاحتفاظ")]
    public int? RetentionYears { get; set; }

    public static DocumentClassificationInput From(DocumentClassification classification) => new()
    {
        Code = classification.Code,
        NameAr = classification.NameAr,
        NameEn = classification.NameEn,
        RetentionYears = classification.RetentionYears
    };

    public void ApplyTo(DocumentClassification classification)
    {
        classification.Code = Code!.Trim();
        classification.NameAr = NameAr!.Trim();
        classification.NameEn = NameEn;
        classification.RetentionYears = RetentionYears;
    }
}

/// <summary>A loan's borrower and dates; its state follows them.</summary>
public class LoanInput
{
    [Required(ErrorMessage = "المستعير مطلوب")]
    [StringLength(200, ErrorMessage = "اسم المستعير أطول من 200 حرف")]
    [Display(Name = "المستعير")]
    public string? Borrower { get; set; }

    [Required(ErrorMessage = "تاريخ الإعارة مطلوب")]
    [DataType(DataType.Date)]
    [Display(Name = "تاريخ الإعارة")]
    public DateTime? LoanDate { get; set; }

    [Required(ErrorMessage = "تاريخ الاستحقاق مطلوب")]
    [DataType(DataType.Date)]
    [Display(Name = "تاريخ الاستحقاق")]
    [HrDateNotBefore(nameof(LoanDate))]
    public DateTime? DueDate { get; set; }
}

public class LoanCreateInput : LoanInput
{
    [Required(ErrorMessage = "عنصر الأرشيف مطلوب")]
    [Display(Name = "عنصر الأرشيف")]
    public Guid? ArchiveItemId { get; set; }
}

public class LoanEditInput : LoanInput
{
    [DataType(DataType.Date)]
    [Display(Name = "تاريخ الإعادة")]
    [HrDateNotBefore(nameof(LoanDate))]
    public DateTime? ReturnedDate { get; set; }

    public static LoanEditInput From(LoanRecord loan) => new()
    {
        Borrower = loan.Borrower,
        LoanDate = loan.LoanDate,
        DueDate = loan.DueDate,
        ReturnedDate = loan.ReturnedDate
    };
}

/// <summary>A paper file's box, pages and condition.</summary>
public class PhysicalFileInput
{
    [StringLength(100, ErrorMessage = "رقم الصندوق أطول من 100 حرف")]
    [Display(Name = "رقم الصندوق")]
    public string? BoxNumber { get; set; }

    [Range(1, 100000, ErrorMessage = "عدد الصفحات بين 1 و100000")]
    [Display(Name = "عدد الصفحات")]
    public int? PageCount { get; set; }

    [StringLength(200, ErrorMessage = "الحالة أطول من 200 حرف")]
    [Display(Name = "الحالة")]
    public string? Condition { get; set; }

    public static PhysicalFileInput From(PhysicalFileRecord file) => new() { BoxNumber = file.BoxNumber, PageCount = file.PageCount, Condition = file.Condition };

    public void ApplyTo(PhysicalFileRecord file)
    {
        file.BoxNumber = BoxNumber;
        file.PageCount = PageCount;
        file.Condition = Condition;
    }
}

public class PhysicalFileCreateInput : PhysicalFileInput
{
    [Required(ErrorMessage = "عنصر الأرشيف مطلوب")]
    [Display(Name = "عنصر الأرشيف")]
    public Guid? ArchiveItemId { get; set; }
}

/// <summary>A digital file: the uploaded file and nothing else. Its size and its SHA-256 are the file store's.</summary>
public class DigitalFileInput
{
    [Required(ErrorMessage = ArchiveDigitalFiles.FileRequiredMessage)]
    [Display(Name = "الملف الرقمي")]
    public Guid? FileId { get; set; }
}

public class DigitalFileCreateInput : DigitalFileInput
{
    [Required(ErrorMessage = "عنصر الأرشيف مطلوب")]
    [Display(Name = "عنصر الأرشيف")]
    public Guid? ArchiveItemId { get; set; }
}

/// <summary>P-13: whose an item with no employee is, and why the person says so.</summary>
public class ArchiveEmployeeLinkInput
{
    [Required(ErrorMessage = "عنصر الأرشيف مطلوب")]
    [Display(Name = "عنصر الأرشيف")]
    public Guid? ArchiveItemId { get; set; }

    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Required(ErrorMessage = ArchiveEmployeeLinks.ReasonRequiredMessage)]
    [StringLength(ArchiveEmployeeLinkRequest.TextMaxLength, ErrorMessage = "السبب أطول من 1000 حرف")]
    [Display(Name = "السبب")]
    public string? Reason { get; set; }
}

/// <summary>An index entry's keywords and summary; an entry with neither finds nothing.</summary>
public class ArchiveIndexEntryInput : IValidatableObject
{
    [StringLength(1000, ErrorMessage = "الكلمات المفتاحية أطول من 1000 حرف")]
    [Display(Name = "الكلمات المفتاحية")]
    public string? Keywords { get; set; }

    [StringLength(4000, ErrorMessage = "الملخص أطول من 4000 حرف")]
    [Display(Name = "الملخص")]
    public string? Summary { get; set; }

    public static ArchiveIndexEntryInput From(ArchiveIndexEntry entry) => new() { Keywords = entry.Keywords, Summary = entry.Summary };

    public void ApplyTo(ArchiveIndexEntry entry)
    {
        entry.Keywords = Keywords;
        entry.Summary = Summary;
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Keywords) && string.IsNullOrWhiteSpace(Summary))
            yield return new ValidationResult("اكتب كلمات مفتاحية أو ملخصاً", [nameof(Keywords)]);
    }
}

public class ArchiveIndexEntryCreateInput : ArchiveIndexEntryInput
{
    [Required(ErrorMessage = "عنصر الأرشيف مطلوب")]
    [Display(Name = "عنصر الأرشيف")]
    public Guid? ArchiveItemId { get; set; }
}
