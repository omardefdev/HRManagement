using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;

namespace HR.Contracts.Web.ViewModels;

/// <summary>
/// Input for opening a leave balance.
/// <para>
/// Binding the <c>LeaveBalance</c> entity directly exposed <c>Used</c> — the consumed-days counter
/// that leave approval maintains — alongside <c>Id</c> and <c>TenantId</c>. A balance can only be
/// opened with nothing consumed; days are consumed by approving leave, never by typing a number
/// into a form.
/// </para>
/// <para>
/// PLAN-71 (P-5, P-7): no number at all — the balance gets the policy's entitlement in proportion to the employee's service start, as
/// the hire and the year's opening give it. A number one person types never enters a balance: a correction is an adjustment that a
/// second person approves.
/// </para>
/// </summary>
public class LeaveBalanceCreateViewModel
{
    [Display(Name = "الموظف")]
    [Required(ErrorMessage = "الموظف مطلوب")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "نوع الإجازة")]
    public LeaveType LeaveType { get; set; }

    [Display(Name = "السنة")]
    [Range(2000, 2200, ErrorMessage = "سنة غير صالحة")]
    public int Year { get; set; } = DateTime.UtcNow.Year;
}
