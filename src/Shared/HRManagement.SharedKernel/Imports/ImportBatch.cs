using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HRManagement.SharedKernel.Imports;

/// <summary>What a file brings. The number of a batch counts per agency and kind.</summary>
public enum ImportBatchKind
{
    [Display(Name = "الوحدات والموظفون")]
    UnitsAndEmployees = 0,

    [Display(Name = "الرواتب والحسابات")]
    PayAndAccounts = 1,

    [Display(Name = "تأكيد المصرف")]
    BankConfirmation = 2
}

/// <summary>PLAN-82 (P-5): the life of a file. The first two and «قيد التطبيق» are open; an agency has one open batch of a kind.</summary>
public enum ImportBatchStatus
{
    [Display(Name = "قيد الفحص")]
    Checking = 0,

    [Display(Name = "جاهز للتطبيق")]
    Ready = 1,

    /// <summary>The check found nothing in it that can be applied.</summary>
    [Display(Name = "مرفوض")]
    Rejected = 2,

    [Display(Name = "قيد التطبيق")]
    Applying = 3,

    [Display(Name = "مطبَّق")]
    Applied = 4,

    [Display(Name = "ملغى")]
    Cancelled = 5
}

/// <summary>Who does something to a batch: the user's id, and the name his session gives him.</summary>
public sealed record ImportActor(Guid Id, string? Name)
{
    public const int NameMaxLength = 200;
}

/// <summary>
/// PLAN-82 (P-5): one uploaded file. The file itself is not kept: its name without a path, its size and its SHA-256 are, and its rows'
/// content as protected text until the batch ends (<see cref="ImportRow.Content"/>). Who uploaded and who applied are two people.
/// </summary>
public class ImportBatch : AuditableEntity
{
    public ImportBatchKind Kind { get; set; }

    public int Number { get; set; }

    [MaxLength(200)]
    public string FileName { get; set; } = string.Empty;

    public long FileSize { get; set; }

    [MaxLength(64)]
    public string FileSha256 { get; set; } = string.Empty;

    public ImportBatchStatus Status { get; set; } = ImportBatchStatus.Checking;

    /// <summary>The bank's letter, for a bank's file; none for the others.</summary>
    [MaxLength(100)]
    public string? Reference { get; set; }

    /// <summary>What the reader saw and did not read (another service's sheet, a heading nobody knows).</summary>
    [MaxLength(2000)]
    public string? FileNotes { get; set; }

    /// <summary>Why the batch stands still until somebody presses «متابعة», or why it ended without a person.</summary>
    [MaxLength(500)]
    public string? Halt { get; set; }

    public Guid UploadedBy { get; set; }

    /// <summary>The two people's names as their sessions gave them, for the printed reconciliation (P-11).</summary>
    [MaxLength(ImportActor.NameMaxLength)]
    public string? UploadedByName { get; set; }

    public Guid? AppliedBy { get; set; }

    [MaxLength(ImportActor.NameMaxLength)]
    public string? AppliedByName { get; set; }

    /// <summary>When the second person started the application.</summary>
    public DateTime? ApplyStartedAt { get; set; }

    public Guid? CancelledBy { get; set; }

    public DateTime? EndedAt { get; set; }

    /// <summary>When a step last ended.</summary>
    public DateTime LastMovedAt { get; set; }

    public bool IsOpen => Status is ImportBatchStatus.Checking or ImportBatchStatus.Ready or ImportBatchStatus.Applying;

    /// <summary>A step is at work or on its way, and nothing holds it.</summary>
    public bool IsMoving => Halt is null && Status is ImportBatchStatus.Checking or ImportBatchStatus.Applying;
}
