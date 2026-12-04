using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using IT.Infrastructure.Domain.Enums;

namespace IT.Infrastructure.Domain.Entities;

[Display(Name = "جهاز المستخدم")]
public class UserDevice : AuditableEntity
{
    [Required]
    [Display(Name = "رقم الأصل")]
    public string AssetTag { get; set; } = default!;

    [Display(Name = "مخصص لـ")]
    public Guid? AssignedTo { get; set; }

    [Display(Name = "نوع الجهاز")]
    public DeviceType DeviceType { get; set; }

    [Display(Name = "الرقم التسلسلي")]
    public string? SerialNumber { get; set; }

    [Display(Name = "الحالة")]
    public DeviceStatus Status { get; set; }

    /// <summary>
    /// PLAN-62 (§3): the separation whose clearance holds this device open. Its party marks it (the device stays assigned) and reports it;
    /// IT receives it from the leaver with a reference (<c>ReturnFromLeaver</c>), which closes the item and clears the mark.
    /// </summary>
    [Display(Name = "معلّق بفصل")]
    public Guid? PendingSeparationRecordId { get; set; }

    /// <summary>PLAN-62: the reference of the evidence that the device came back from a leaver (a receipt, a ticket, a document number).</summary>
    [Display(Name = "مرجع دليل الاستلام")]
    [StringLength(256)]
    public string? ReturnEvidenceRef { get; set; }
}
