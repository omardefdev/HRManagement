using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;
using IDCard.Domain.Entities;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace IDCard.Web.Models;

/// <summary>
/// PLAN-85 (P-10): what the form of an access permission posts. The employee is chosen first and is not posted: the card names him, and the
/// action checks the card itself (<see cref="Controllers.IssuedCardLookupController.Usable"/>).
/// </summary>
public sealed class AccessPermissionInput
{
    public Guid Id { get; set; }

    [BindNever]
    [Display(Name = "الموظف")]
    public Guid? HolderId { get; set; }

    [Required(ErrorMessage = "البطاقة مطلوبة")]
    [Display(Name = "البطاقة")]
    [HrLookup(HrLookupKind.IssuedCard, OfEmployee = nameof(HolderId))]
    public Guid? IssuedCardId { get; set; }

    [Required(ErrorMessage = "المورد مطلوب")]
    [Display(Name = "المورد")]
    public string Resource { get; set; } = null!;

    [Display(Name = "مستوى الوصول")]
    public string? AccessLevel { get; set; }

    [Display(Name = "ساري من")]
    public DateOnly? ValidFrom { get; set; }

    [HrDateNotBefore(nameof(ValidFrom))]
    [Display(Name = "ساري إلى")]
    public DateOnly? ValidTo { get; set; }

    public static AccessPermissionInput From(AccessPermission permission) => new()
    {
        Id = permission.Id,
        HolderId = permission.IssuedCard?.EmployeeId,
        IssuedCardId = permission.IssuedCardId,
        Resource = permission.Resource,
        AccessLevel = permission.AccessLevel,
        ValidFrom = permission.ValidFrom,
        ValidTo = permission.ValidTo
    };

    public void ApplyTo(AccessPermission permission)
    {
        permission.IssuedCardId = IssuedCardId!.Value;
        permission.Resource = Resource;
        permission.AccessLevel = AccessLevel;
        permission.ValidFrom = ValidFrom;
        permission.ValidTo = ValidTo;
    }
}
