using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

/// <summary>
/// PLAN-78 (P-4, G-TBH-01): a consent is a dated record that nobody edits. It is recorded from the medical record's page with its purpose,
/// its last day and the signed document (a file of the file store), at the moment it is recorded — never a date from the form. Its one
/// change is its withdrawal (who, when and why), written once. A record may hold several, and several may be active at once. No action of
/// the medical record writes one; <c>HealthDbContext</c> refuses any other change to a saved row, and its deletion.
/// </summary>
[Display(Name = "الموافقة الطبية")]
public class MedicalConsent : BaseEntity
{
    public const int PurposeMaxLength = 256;
    public const int NameMaxLength = 200;
    public const int ReasonMaxLength = 500;
    public const int ReferenceMaxLength = 64;

    /// <summary>The reference of the consents carried over from the medical record's four old fields.</summary>
    public const string CarriedOverReference = "ترحيل PLAN-78";

    public Guid MedicalRecordId { get; set; }

    [Display(Name = "الغرض")]
    [MaxLength(PurposeMaxLength)]
    [AuditRedact]
    public string Purpose { get; set; } = string.Empty;

    /// <summary>Its start: the moment it was recorded (UTC).</summary>
    [Display(Name = "تاريخ الموافقة")]
    public DateTime GivenAt { get; set; }

    /// <summary>
    /// Its end (UTC, exclusive): the start of the day after its last day in Damascus for a consent recorded on the page. Null only for a
    /// consent carried over from an old record that had no expiry.
    /// </summary>
    [Display(Name = "تنتهي في")]
    public DateTime? ExpiresAt { get; set; }

    /// <summary>The signed document, a file the file store accepted for this consent. Null only for a carried-over or seeded consent.</summary>
    [Display(Name = "المستند الموقّع")]
    public Guid? DocumentFileId { get; set; }

    [Display(Name = "المصدر")]
    public MedicalConsentOrigin Origin { get; set; }

    [MaxLength(ReferenceMaxLength)]
    public string? Reference { get; set; }

    public Guid? RecordedBy { get; set; }

    [Display(Name = "سجّلها")]
    [MaxLength(NameMaxLength)]
    public string? RecordedByName { get; set; }

    [Display(Name = "تاريخ السحب")]
    public DateTime? WithdrawnAt { get; set; }

    public Guid? WithdrawnBy { get; set; }

    [Display(Name = "سحبها")]
    [MaxLength(NameMaxLength)]
    public string? WithdrawnByName { get; set; }

    [Display(Name = "سبب السحب")]
    [MaxLength(ReasonMaxLength)]
    [AuditRedact]
    public string? WithdrawalReason { get; set; }

    public MedicalRecord? MedicalRecord { get; set; }
}
