using System.Security.Claims;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Policy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults;

/// <summary>Helpers to recognize Keycloak service-account principals (IAM-004).</summary>
public static class ServiceCallerPrincipal
{
    public static bool IsServiceAccount(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return false;

        // PLAN-42: azp is set by Keycloak and decides when present. A signed-in user carries azp=hr-gateway-client, so a user who
        // is merely named service-account-x is not a service, and the gateway proof check can rely on this answer.
        var azp = user.FindFirst("azp")?.Value ?? user.FindFirst("client_id")?.Value;
        if (!string.IsNullOrWhiteSpace(azp))
            return ServiceClientIds.All.Contains(azp, StringComparer.OrdinalIgnoreCase);

        // Keycloak service accounts typically have preferred_username like "service-account-svc-payroll"
        var preferred = user.FindFirst("preferred_username")?.Value
            ?? user.Identity?.Name;
        return !string.IsNullOrWhiteSpace(preferred)
            && preferred.StartsWith("service-account-", StringComparison.OrdinalIgnoreCase);
    }

    public static string? GetClientId(ClaimsPrincipal? user)
    {
        if (user is null)
            return null;
        return user.FindFirst("azp")?.Value
            ?? user.FindFirst("client_id")?.Value
            ?? ExtractFromPreferredUsername(user.FindFirst("preferred_username")?.Value);
    }

    public static bool HasScope(ClaimsPrincipal? user, string scope)
    {
        if (user is null || string.IsNullOrWhiteSpace(scope))
            return false;

        foreach (var claim in user.FindAll("scope").Concat(user.FindAll("scp")))
        {
            var parts = claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Any(p => string.Equals(p, scope, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return user.HasClaim("scope", scope);
    }

    private static string? ExtractFromPreferredUsername(string? preferred)
    {
        if (string.IsNullOrWhiteSpace(preferred))
            return null;
        const string prefix = "service-account-";
        return preferred.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? preferred[prefix.Length..]
            : null;
    }
}

public static class ServiceAuthorizationExtensions
{
    /// <summary>Registers S2S authorization policies (IAM-004).</summary>
    public static IServiceCollection AddServiceToServiceAuthorizationPolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(ServicePolicies.DirectorySync, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.DirectorySync)
                && IsAllowedClient(ctx.User, ServiceClientIds.ItInfra)));

            // PLAN-42 (section 8): these replace HrCoreLookupS2S, which any signed-in user passed.
            // PLAN-76 (P-6): since the active regime's route has its own policy, this one guards the payroll blockers alone: Payroll.
            options.AddPolicy(ServicePolicies.HrCoreInternalS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.Payroll)));

            // PLAN-76 (P-6): the active regime's route alone, for its callers (HR.Contracts, HR.Movements) and Compliance; the payroll blockers
            // are not opened to Compliance.
            options.AddPolicy(ServicePolicies.HrCoreActiveRegimeS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrContracts, ServiceClientIds.HrMovements, ServiceClientIds.Compliance)));

            options.AddPolicy(ServicePolicies.HrCoreLifecycleS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrContracts, ServiceClientIds.HrMovements)));

            // PLAN-64 (§1, P-4): the service record an end-of-service settlement reads — HR.Contracts at the execution, Payroll at a
            // recalculation. Its own policy: HrCoreLifecycleS2S admits no Payroll, and widening it is not this plan's.
            options.AddPolicy(ServicePolicies.HrCoreServiceRecordS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrContracts, ServiceClientIds.Payroll)));

            // PLAN-72 (P-6): whether an employee may be moved, asked at every decision on a movement — HR.Movements alone, with the scope
            // its service account already holds. Its own policy: the lifecycle and service-record policies are not widened.
            options.AddPolicy(ServicePolicies.HrCoreMovementEligibilityS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrMovements)));

            // PLAN-77 (P-6): an employee's status and nothing else, for IDCard alone, with the scope every such route asks for. Its own policy:
            // the lifecycle, service-record and movement policies are not widened.
            options.AddPolicy(ServicePolicies.HrCoreEmployeeStatusS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.IdCard)));

            // PLAN-72 (P-6): whether an employee has an open separation record — HR.Contracts' first service route, HR.Movements alone.
            options.AddPolicy(ServicePolicies.ContractsOpenSeparationS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrContractsLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrMovements)));

            // PLAN-69 (P-5): the agencies' ids and states, for the daily reconciliation of each service's KnownTenants. Read-only; the
            // services whose service account already holds hr-core.lookup (the other services learn their agencies otherwise).
            options.AddPolicy(ServicePolicies.HrCoreAgencyDirectory, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User,
                    ServiceClientIds.HrContracts, ServiceClientIds.HrMovements, ServiceClientIds.Payroll,
                    ServiceClientIds.AdminLogistics, ServiceClientIds.Compliance, ServiceClientIds.AuthDirectory)));

            // PLAN-42 (G-COD-05): the internal generate and preview; which kind a client owns is checked per request.
            options.AddPolicy(ServicePolicies.CodeGenerate, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreWorkflow)
                && CodeKindOwners.IsOwnerOfAnyKind(ServiceCallerPrincipal.GetClientId(ctx.User))));

            options.AddPolicy(ServicePolicies.FileStorageReferences, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.FileStorageReferences)
                && IsAllowedClient(ctx.User,
                    ServiceClientIds.HrCore,
                    ServiceClientIds.HrContracts,
                    ServiceClientIds.HrTraining,
                    ServiceClientIds.IdCard,
                    ServiceClientIds.RecordsArchive,
                    ServiceClientIds.AdminLogistics,
                    // PLAN-37: complaint and legal-case attachments (ComplaintsController, ComplianceExtendedControllers).
                    ServiceClientIds.Compliance,
                    // PLAN-78 (P-4): a medical consent's signed document (MedicalRecordsController.RecordConsent).
                    ServiceClientIds.HrHealth)));

            options.AddPolicy(ServicePolicies.DsarSubjectRead, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.DsarSubjectRead)
                && IsAllowedClient(ctx.User, ServiceClientIds.Compliance)));

            // PLAN-42 (G-IAM-13): erasing has its own scope; dsar.subject.read erases nothing.
            options.AddPolicy(ServicePolicies.DsarSubjectErase, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.DsarSubjectErase)
                && IsAllowedClient(ctx.User, ServiceClientIds.Compliance)));

            // PLAN-73 (P-8): the estimate of a transfer's pay effect and the grades in force, before the approval — HR.Movements alone,
            // with a scope of its own. The grades' lookup below stays HR.Core's.
            options.AddPolicy(ServicePolicies.PayrollMovementPreviewS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.PayrollMovementPreview)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrMovements)));

            // HCM-027: HR.Core validates offer salaries against Payroll grade bounds.
            options.AddPolicy(ServicePolicies.PayrollGradeLookup, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.PayrollGradesRead)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrCore)));

            // PLAN-82 (P-11): what Payroll and HR.Contracts received of an imported batch, for HR.Core's reconciliation alone.
            options.AddPolicy(ServicePolicies.PayrollAgencyImportS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.PayrollAgencyImportRead)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrCore)));
            options.AddPolicy(ServicePolicies.ContractsAgencyImportS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrContractsLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrCore)));

            // PLAN-30 (FS-030): HR.Core uploads candidate documents to File.Storage on behalf of anonymous candidates.
            options.AddPolicy(ServicePolicies.FileStorageServiceUpload, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.FileStorageServiceUpload)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrCore)));

            // PLAN-42 (G-POL-08): the internal enforce endpoint; which domain a client owns is checked per request.
            options.AddPolicy(ServicePolicies.PolicyEnforceS2S, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreWorkflow)
                && PolicyDomainOwners.IsOwnerOfAnyDomain(ServiceCallerPrincipal.GetClientId(ctx.User))));

            // PLAN-50 (P-5): the delegations of a user, for the movement approvals (D-50-3); the tenant is the call's X-Tenant-ID only.
            options.AddPolicy(ServicePolicies.ApprovalDelegationRead, p => p.RequireAssertion(ctx =>
                ServiceCallerPrincipal.IsServiceAccount(ctx.User)
                && ServiceCallerPrincipal.HasScope(ctx.User, ServiceScopes.HrCoreLookup)
                && IsAllowedClient(ctx.User, ServiceClientIds.HrMovements)));

            // EVD-003: CI/service accounts publish evidence; append-only (no update/delete policy). PLAN-51 (D-51-5): only the clients of
            // Evidence:IngestClients, empty by default, so nobody publishes until a client is named.
            options.AddPolicy(ServicePolicies.EvidenceIngest, p => p.AddRequirements(
                new ConfiguredServiceClientsRequirement(ServiceScopes.EvidenceIngest, HrManagementPolicies.EvidenceIngestClientsKey)));
        });

        services.AddSingleton<IAuthorizationHandler, ConfiguredServiceClientsHandler>();
        return services;
    }

    internal static bool IsAllowedClient(ClaimsPrincipal user, params string[] allowed)
    {
        var clientId = ServiceCallerPrincipal.GetClientId(user);
        return !string.IsNullOrWhiteSpace(clientId)
            && allowed.Any(a => string.Equals(a, clientId, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>PLAN-51 (D-51-5): a service account with <see cref="Scope"/> whose client is listed under <see cref="ClientsKey"/>; none by default.</summary>
public sealed class ConfiguredServiceClientsRequirement(string scope, string clientsKey) : IAuthorizationRequirement
{
    public string Scope { get; } = scope;

    public string ClientsKey { get; } = clientsKey;
}

public sealed class ConfiguredServiceClientsHandler(IServiceProvider services) : AuthorizationHandler<ConfiguredServiceClientsRequirement>
{
    public static IReadOnlyList<string> Clients(IConfiguration? configuration, string key) =>
        configuration?.GetSection(key).Get<string[]>()?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList() ?? [];

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ConfiguredServiceClientsRequirement requirement)
    {
        var clients = Clients(services.GetService<IConfiguration>(), requirement.ClientsKey);
        if (clients.Count > 0
            && ServiceCallerPrincipal.IsServiceAccount(context.User)
            && ServiceCallerPrincipal.HasScope(context.User, requirement.Scope)
            && ServiceAuthorizationExtensions.IsAllowedClient(context.User, [.. clients]))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
