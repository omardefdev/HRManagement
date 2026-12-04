namespace Auth.Directory.Domain.Entities;

/// <summary>PLAN-62: the values of <see cref="AuthUser.IdpProvisioningStatus"/>.</summary>
public static class IdpProvisioningStatuses
{
    /// <summary>The local account exists; its Keycloak user is not confirmed yet (or the sync is off where it is not required).</summary>
    public const string Pending = "Pending";

    /// <summary>The Keycloak user exists, is linked by <see cref="AuthUser.KeycloakUserId"/>, holds the default roles and was read back.</summary>
    public const string Succeeded = "Succeeded";

    /// <summary>The last attempt failed; <see cref="AuthUser.IdpProvisioningError"/> says why. A retry can move it to Succeeded.</summary>
    public const string Failed = "Failed";
}
