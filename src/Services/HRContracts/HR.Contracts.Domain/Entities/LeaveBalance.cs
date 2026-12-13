using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// A leave balance of one employee, type and year. PLAN-71 (§1): its two numbers are the sums of its ledger lines (<see cref="LeaveBalanceEntry"/>)
/// and only <c>LeaveBalanceLedger</c> changes them.
/// </summary>
[Display(Name = "رصيد الإجازات")]
public class LeaveBalance : BaseEntity
{
    [Display(Name = "الموظف")]
    [Required]
    public Guid EmployeeId { get; set; }

    [Display(Name = "نوع الإجازة")]
    public LeaveType LeaveType { get; set; }

    [Display(Name = "السنة")]
    public int Year { get; set; }

    [Display(Name = "الاستحقاق الكلي (أيام)")]
    public int TotalEntitlement { get; set; }

    [Display(Name = "المستخدم (أيام)")]
    public int Used { get; set; }

    [Display(Name = "المتبقي (أيام)")]
    public int Remaining => TotalEntitlement - Used;

    /// <summary>
    /// PLAN-71 (P-5, P-6): the date this year's entitlement counts from when it was cut to a service start inside the year (the accrual
    /// sets it); empty means 1 January — a whole year, as for every balance made before the ledger. The settlement earns the entitlement
    /// from this date.
    /// </summary>
    [Display(Name = "يُحتسب الاستحقاق من")]
    public DateOnly? EntitlementFrom { get; set; }
}
