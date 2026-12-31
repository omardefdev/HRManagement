using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;

namespace Auth.Directory.Web.Models;

/// <summary>
/// PLAN-85 (P-7, P-9): what a directory entry's form takes. The unit is the employee's own; the state and the time of the synchronisation
/// are the server's, as <c>DirectoryEntrySyncService</c> writes them.
/// </summary>
public sealed class DirectoryEntryInput
{
    [Display(Name = "الموظف")]
    [Required(ErrorMessage = "الموظف مطلوب")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "الاسم المعروض")]
    [Required(ErrorMessage = "الاسم المعروض مطلوب")]
    public string? DisplayName { get; set; }

    [Display(Name = "البريد الإلكتروني الرئيسي")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني الرئيسي: عنوان غير صالح")]
    public string? PrimaryEmail { get; set; }

    [Display(Name = "الهاتف الرئيسي")]
    public string? PrimaryPhone { get; set; }

    [Display(Name = "الوحدة التنظيمية الرئيسية")]
    [HrLookup(HrLookupKind.OrgUnit, OfEmployee = nameof(EmployeeId))]
    public Guid? PrimaryOrgUnitId { get; set; }
}
