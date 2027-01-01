using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;
using IT.Infrastructure.Domain.Enums;

namespace IT.Infra.Web.Models;

/// <summary>PLAN-85 (P-7): what the edit of a ticket takes. Its state, its assignee and its provisioning are other actions'.</summary>
public sealed class SupportTicketInput
{
    [Display(Name = "ملخص المشكلة")]
    [Required(ErrorMessage = "ملخص المشكلة مطلوب")]
    public string? IssueSummary { get; set; }

    [Display(Name = "الوصف")]
    public string? Description { get; set; }

    [Display(Name = "مُبلغ بواسطة")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? ReportedBy { get; set; }
}

/// <summary>
/// PLAN-85 (P-7): what a technical permission's form takes. The permission is an employee's: the separation's clearance looks for it by
/// his id. The separation that revoked it is the server's.
/// </summary>
public sealed class SystemPermissionInput
{
    [Display(Name = "الموظف")]
    [Required(ErrorMessage = "الموظف مطلوب")]
    [HrLookup(HrLookupKind.Employee, InService = true)]
    public Guid? UserId { get; set; }

    [Display(Name = "النظام")]
    [Required(ErrorMessage = "النظام مطلوب")]
    public string? System { get; set; }

    [Display(Name = "الأدوار")]
    public string? Roles { get; set; }

    [Display(Name = "تاريخ المنح")]
    public DateTime GrantedAt { get; set; }

    [Display(Name = "تاريخ السحب")]
    [HrDateNotBefore(nameof(GrantedAt))]
    public DateTime? RevokedAt { get; set; }
}

/// <summary>
/// PLAN-85 (P-7): what a device's form takes. The asset's number is generated, and the clearance's mark and its evidence are written by the
/// separation and by the receipt from the leaver only (PLAN-62).
/// </summary>
public sealed class UserDeviceInput
{
    [Display(Name = "مخصص لـ")]
    [HrLookup(HrLookupKind.Employee, InService = true)]
    public Guid? AssignedTo { get; set; }

    [Display(Name = "نوع الجهاز")]
    public DeviceType DeviceType { get; set; }

    [Display(Name = "الرقم التسلسلي")]
    public string? SerialNumber { get; set; }

    [Display(Name = "الحالة")]
    public DeviceStatus Status { get; set; }
}
