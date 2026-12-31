using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Imports;

namespace HR.Core.Domain.Entities;

/// <summary>
/// PLAN-82 (P-11, D-OPS-7): the HR director's signature on the reconciliation of an applied import, given once and by himself on the page. It
/// keeps the numbers he signed: the page and the printed document show those from then on, whatever the services receive later.
/// </summary>
public class AgencyImportSignature : BaseEntity
{
    public const int RoleMaxLength = 100;
    public const int NoteMaxLength = 1000;

    public Guid BatchId { get; set; }

    public Guid SignedBy { get; set; }

    /// <summary>His name and his role as his session gave them.</summary>
    [MaxLength(ImportActor.NameMaxLength)]
    public string SignerName { get; set; } = string.Empty;

    [MaxLength(RoleMaxLength)]
    public string SignerRole { get; set; } = string.Empty;

    public DateTime SignedAt { get; set; }

    /// <summary>Mandatory while the numbers did not match.</summary>
    [MaxLength(NoteMaxLength)]
    public string? Note { get; set; }

    public bool Matched { get; set; }

    /// <summary>The signed numbers as text: counts and ids, nothing a row of the file held.</summary>
    public string Numbers { get; set; } = string.Empty;
}
