using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// PLAN-62 (§3): one item of a leaver's clearance, reported by the service that owns it (custody by Admin.Logistics, a device by IT.Infra)
/// and closed only by that service's own path, with its evidence. HR reads it; HR has no action to close or exempt it (rule 4). One row
/// per (record, service, item reference): the first event of either kind (the report or the closure) makes it, the other completes it.
/// </summary>
[Display(Name = "بند براءة الذمة")]
public class SeparationClearanceItem : BaseEntity
{
    [Required]
    public Guid SeparationRecordId { get; set; }

    [Display(Name = "الخدمة")]
    [MaxLength(64)]
    public string Service { get; set; } = string.Empty;

    [Display(Name = "نوع البند")]
    [MaxLength(32)]
    public string? ItemType { get; set; }

    [Display(Name = "مرجع البند")]
    [MaxLength(128)]
    public string ItemRef { get; set; } = string.Empty;

    [Display(Name = "الوصف")]
    [MaxLength(512)]
    public string? Description { get; set; }

    [Display(Name = "مميز")]
    public bool IsPrivileged { get; set; }

    [Display(Name = "الحالة")]
    public SeparationClearanceItemStatus Status { get; set; } = SeparationClearanceItemStatus.Open;

    /// <summary><c>Returned</c>, <c>Lost</c>, <c>WrittenOff</c> or <c>Withdrawn</c> (the message contracts' resolutions).</summary>
    [Display(Name = "طريقة الإغلاق")]
    [MaxLength(32)]
    public string? Resolution { get; set; }

    [Display(Name = "مرجع الدليل")]
    [MaxLength(256)]
    public string? EvidenceRef { get; set; }

    [Display(Name = "أغلقه")]
    public Guid? ClosedByUserId { get; set; }

    /// <summary>A loss's book value (PLAN-64 decides a charge).</summary>
    [Display(Name = "القيمة الدفترية")]
    public decimal? LiabilityAmount { get; set; }

    [Display(Name = "تاريخ البلاغ")]
    public DateTime? ReportedAt { get; set; }

    [Display(Name = "تاريخ الإغلاق")]
    public DateTime? ClosedAt { get; set; }

    public virtual SeparationRecord? SeparationRecord { get; set; }

    public bool IsSettled => Status is SeparationClearanceItemStatus.Closed or SeparationClearanceItemStatus.Withdrawn;
}
