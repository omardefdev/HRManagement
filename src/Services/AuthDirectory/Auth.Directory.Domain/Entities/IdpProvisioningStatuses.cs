using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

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

    /// <summary>
    /// PLAN-82 (P-9): the login of an imported employee, whose Keycloak user is made later by a batch («تزويد الحسابات»). It is neither a
    /// failure nor a drift: nobody has asked Keycloak for it yet.
    /// </summary>
    public const string Deferred = "Deferred";
}

/// <summary>PLAN-82 (P-9): the state of a login as its lists filter it: the names of <see cref="IdpProvisioningStatuses"/>, and none.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LoginProvisioningState>))]
public enum LoginProvisioningState
{
    [Display(Name = "مؤجَّل")]
    Deferred,

    [Display(Name = "بانتظار التزويد")]
    Pending,

    [Display(Name = "مزوَّد")]
    Succeeded,

    [Display(Name = "فشل التزويد")]
    Failed,

    /// <summary>A login from before PLAN-62.</summary>
    [Display(Name = "بلا حالة")]
    None
}
