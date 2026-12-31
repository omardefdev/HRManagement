using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace Auth.Directory.Domain.Entities;

/// <summary>
/// PLAN-82 (P-9): one act of «تزويد الحسابات». Its logins carry its id (<see cref="AuthUser.IdpProvisioningBatchId"/>) and their own state,
/// so what is provisioned, waiting or failed is read from them and never kept twice.
/// </summary>
[Display(Name = "دفعة تزويد حسابات")]
public class IdentityProvisioningBatch : AuditableEntity
{
    [Display(Name = "طلبها")]
    public Guid RequestedBy { get; set; }

    [Display(Name = "عدد الحسابات")]
    public int Requested { get; set; }
}
