using Auth.Directory.Infrastructure.Keycloak;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-62 (rule 3): a Keycloak failure a retry may cure — an HTTP error, a timeout, a 5xx. It is an <see cref="HttpRequestException"/>, so
/// the bus retries it and a party's last attempt faults (PLAN-40's <c>PartyAckFlow</c>). The message is Arabic and names the cause.
/// </summary>
public sealed class IdentityProviderUnavailableException(string message) : HttpRequestException(message);

/// <summary>
/// PLAN-62 (rule 3): a failure no retry cures — the admin client refused (401/403), a user that stays enabled, the sync disabled while
/// <c>Keycloak:DirectorySync:Required</c> is true, an attribute Keycloak dropped. An <see cref="InvalidOperationException"/>: the bus does
/// not retry it, and a party faults at once.
/// </summary>
public sealed class IdentityLifecycleException(string message) : InvalidOperationException(message);

/// <summary>
/// PLAN-62 (P-6): the hire party's account is not provisioned yet (<c>Pending</c>, or no login yet). A <see cref="TimeoutException"/>, so
/// the party's retries wait for <c>IEmployeeCreated</c> and its provisioning; the last attempt faults into the hire's intervention.
/// </summary>
public sealed class IdentityProvisioningPendingException(string message) : TimeoutException(message);

internal static class IdentityLifecycleMessages
{
    public const string CutOffPrefix = "تعذّر تعطيل حساب الدخول في Keycloak";
    public const string RestorePrefix = "تعذّرت إعادة حساب الدخول في Keycloak";
    public const string ProvisionPrefix = "تعذّر تزويد حساب الدخول في Keycloak";
    public const string SyncDisabledRequired = "المزامنة مع Keycloak معطّلة والإعداد يشترطها (Keycloak:DirectorySync:Required)";

    /// <summary>The exception for a failed call: transient or not, with its cause in Arabic.</summary>
    public static Exception For(string prefix, string step, KeycloakProvisionResult result)
    {
        if (result.Outcome == KeycloakOutcome.Disabled)
            return new IdentityLifecycleException($"{prefix}: {SyncDisabledRequired}");
        if (result.IsAdminRefused)
        {
            return new IdentityLifecycleException(
                $"{prefix}: رفض Keycloak عميل المزامنة directory-sync عند {step} (الرمز {result.StatusCode}) — تحقّق من سرّه ومن أدواره " +
                "manage-users وview-users وquery-users");
        }

        if (result.IsTransient)
            return new IdentityProviderUnavailableException($"{prefix}: لم يُجب Keycloak عند {step} ({result.Detail})");
        return new IdentityLifecycleException($"{prefix}: فشل {step} ({result.Detail})");
    }
}
