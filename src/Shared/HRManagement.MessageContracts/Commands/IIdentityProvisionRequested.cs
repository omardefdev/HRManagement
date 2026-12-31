namespace HRManagement.MessageContracts.Commands;

/// <summary>
/// PLAN-82 (P-9): make the Keycloak user of one login of the directory. Published by Auth.Directory to itself, one for each login of a
/// batch, and for a login that was deferred when its person is hired again. What the user carries is read from the directory's own rows,
/// so the message names nobody and holds no attribute.
/// </summary>
public interface IIdentityProvisionRequested
{
    Guid LoginId { get; }

    /// <summary>The batch that asked; none for a rehire.</summary>
    Guid? BatchId { get; }

    Guid? TenantId { get; }

    int SchemaVersion => 1;
}
