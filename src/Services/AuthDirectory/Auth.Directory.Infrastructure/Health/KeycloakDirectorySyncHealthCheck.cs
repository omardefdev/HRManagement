using Auth.Directory.Infrastructure.Keycloak;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Health;

/// <summary>
/// PLAN-62 (§2, P-6, D-IDA-5): with <c>Keycloak:DirectorySync:Required=true</c>, readiness is red when the sync cannot work — the sync
/// disabled, no client token, or a users query refused (a token alone does not prove the service account's <c>query-users</c>). Without
/// <c>Required</c> it is green whatever the sync does. Its answer is kept for 60 seconds, so the probes do not load Keycloak; a red answer
/// is logged with its reason (outside Development, <c>/health/ready</c> shows the status only).
/// </summary>
public sealed class KeycloakDirectorySyncHealthCheck(
    IConfiguration configuration,
    IServiceScopeFactory scopes,
    ILogger<KeycloakDirectorySyncHealthCheck> logger) : IHealthCheck
{
    public const string Name = "keycloak-directory-sync";
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private HealthCheckResult? _last;
    private DateTime _lastAt;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!DirectorySyncSettings.Required(configuration))
            return HealthCheckResult.Healthy("directory sync not required");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_last is { } cached && DateTime.UtcNow - _lastAt < CacheFor)
                return cached;

            var result = await ProbeAsync(cancellationToken);
            if (result.Status != HealthStatus.Healthy && (_last is null || _last.Value.Status == HealthStatus.Healthy || _last.Value.Description != result.Description))
                logger.LogWarning("Keycloak directory sync not ready: {Reason}", result.Description);
            _last = result;
            _lastAt = DateTime.UtcNow;
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<HealthCheckResult> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!DirectorySyncSettings.Enabled(configuration))
            return HealthCheckResult.Unhealthy("directory sync required (Keycloak:DirectorySync:Required) but disabled (Keycloak:DirectorySync:Enabled=false)");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var scope = scopes.CreateScope();
        var keycloak = scope.ServiceProvider.GetRequiredService<IKeycloakUserProvisioningService>();
        KeycloakProvisionResult probe;
        try
        {
            probe = await keycloak.ProbeAdminAccessAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("directory sync: Keycloak did not answer within 10 s");
        }

        if (probe.Outcome == KeycloakOutcome.Succeeded)
            return HealthCheckResult.Healthy("directory sync: client token and users query answered");
        if (probe.Detail?.Contains("missing admin client credentials", StringComparison.Ordinal) == true)
            return HealthCheckResult.Unhealthy("directory sync: no client token (Keycloak:DirectorySync:AdminClientId or its secret is not set)");
        if (probe.IsAdminRefused && probe.Detail?.StartsWith("token", StringComparison.Ordinal) == true)
            return HealthCheckResult.Unhealthy("directory sync: no client token for directory-sync (secret refused)");
        if (probe.IsAdminRefused)
            return HealthCheckResult.Unhealthy($"directory sync: users query refused ({probe.StatusCode}); the directory-sync service account needs query-users, view-users and manage-users");
        return HealthCheckResult.Unhealthy($"directory sync: Keycloak did not answer ({probe.Detail})");
    }
}
