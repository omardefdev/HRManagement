using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace IDCard.Domain.Entities;

[Display(Name = "سجل الطباعة والتسليم")]
public class CardDeliveryRecord : BaseEntity
{
    [Required]
    [Display(Name = "البطاقة")]
    public Guid IssuedCardId { get; set; }

    [Display(Name = "طبع بواسطة")]
    public Guid? PrintedBy { get; set; }

    [Display(Name = "تاريخ الطباعة")]
    public DateTime? PrintedAt { get; set; }

    [Display(Name = "سُلمت إلى")]
    public Guid? DeliveredTo { get; set; }

    [Display(Name = "تاريخ التسليم")]
    public DateTime? DeliveredAt { get; set; }

    [Display(Name = "إيصال الاستلام")]
    public string? SignatureOrReceipt { get; set; }

    /// <summary>FUN-005: FILE-002 delivery receipt.</summary>
    public Guid? ReceiptFileId { get; set; }

    /// <summary>PLAN-77 (P-7): the card was received by a proxy, not by its holder: his name and what proves his authority.</summary>
    public bool ReceivedByProxy { get; set; }

    [MaxLength(200)]
    [Display(Name = "اسم الوكيل")]
    public string? ProxyName { get; set; }

    [MaxLength(500)]
    [Display(Name = "إثبات الوكالة")]
    public string? ProxyAuthority { get; set; }

    /// <summary>PLAN-77 (P-7): who recorded the delivery.</summary>
    public Guid? DeliveredBy { get; set; }
}
