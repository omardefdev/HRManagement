using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults;

public interface IFileReferenceClient
{
    Task RegisterReferenceAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default);
    Task ReleaseReferenceAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default);
}

/// <summary>
/// PLAN-81 (P-10): what the file store says of a file when a holder registers it. <paramref name="Sha256"/> is there only when the scan is
/// clean. A store of an older release answers none of the three: that reads as «not scanned yet».
/// </summary>
public sealed record FileReferenceAnswer(long? Size = null, string? Sha256 = null, string? ScanStatus = null)
{
    /// <summary>The scan passed the file and its SHA-256 is final.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsClean => ScanStatus == "Clean" && !string.IsNullOrWhiteSpace(Sha256);

    /// <summary>The scan refused the file: infected, or held because it could not be made safe.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsRefused => ScanStatus is "Infected" or "Quarantined";
}

/// <summary>
/// PLAN-81 (P-10): registers a reference and reads the store's answer. Beside <see cref="IFileReferenceClient"/>, whose callers need no answer.
/// </summary>
public interface IFileReferenceReader
{
    Task<FileReferenceAnswer> RegisterAndReadAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default);
}

/// <summary>
/// Delivers file-reference intents for an explicit tenant. The outbox dispatcher runs without a request (no
/// HttpContext, no <see cref="TenantIdFlow"/>), so the tenant comes from each outbox row, never from ambient state.
/// </summary>
public interface ITenantFileReferenceDelivery
{
    Task RegisterReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default);
    Task ReleaseReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default);
}

public sealed class HttpFileReferenceClient(IHttpClientFactory httpClientFactory) : IFileReferenceClient, IFileReferenceReader, ITenantFileReferenceDelivery
{
    private HttpClient CreateClient() => httpClientFactory.CreateClient("FileStorage");

    public Task RegisterReferenceAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, fileId, holderKey, tenantId: null, cancellationToken);

    public Task ReleaseReferenceAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, fileId, holderKey, tenantId: null, cancellationToken);

    public Task RegisterReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, fileId, holderKey, RequireTenant(tenantId), cancellationToken);

    public Task ReleaseReferenceForTenantAsync(Guid tenantId, Guid fileId, string holderKey, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, fileId, holderKey, RequireTenant(tenantId), cancellationToken);

    public async Task<FileReferenceAnswer> RegisterAndReadAsync(Guid fileId, string holderKey, CancellationToken cancellationToken = default)
    {
        using var response = await RequestAsync(HttpMethod.Post, fileId, holderKey, tenantId: null, cancellationToken);
        return await response.Content.ReadFromJsonAsync<FileReferenceAnswer>(cancellationToken) ?? new FileReferenceAnswer();
    }

    private async Task SendAsync(
        HttpMethod method,
        Guid fileId,
        string holderKey,
        Guid? tenantId,
        CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(method, fileId, holderKey, tenantId, cancellationToken);
    }

    private async Task<HttpResponseMessage> RequestAsync(
        HttpMethod method,
        Guid fileId,
        string holderKey,
        Guid? tenantId,
        CancellationToken cancellationToken)
    {
        var client = CreateClient();
        using var request = new HttpRequestMessage(method, FileApiPaths.References(fileId))
        {
            Content = JsonContent.Create(new { holderKey })
        };
        // An explicit tenant wins: ForwardTenantHandler only adds X-Tenant-ID when the header is absent.
        if (tenantId is { } tenant)
            request.Headers.TryAddWithoutValidation(TenantIdMiddleware.HeaderName, tenant.ToString("D"));

        var response = await client.SendAsync(request, cancellationToken);
        try
        {
            return response.EnsureSuccessStatusCode();
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static Guid RequireTenant(Guid tenantId) =>
        tenantId == Guid.Empty
            ? throw new ArgumentException("A tenant id is required to deliver a file reference.", nameof(tenantId))
            : tenantId;
}

public static class FileReferenceClientExtensions
{
    /// <summary>
    /// Registers File.Storage reference client authenticated with a service JWT (IAM-004), calling File.Storage directly (PLAN-69).
    /// Optionally forwards X-Acting-User for audit when an interactive user is present.
    /// </summary>
    public static IServiceCollection AddHrFileReferenceClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // PLAN-69 (P-8): File.Storage directly, with the service's token (audience api-file-storage) and the agency in X-Tenant-ID,
        // as HR.Core's candidate-document upload and Compliance's DSAR collector reach it.
        var baseUrl = HrGatewayConfigurationExtensions.RequireFileStorageBaseUrl(configuration);

        services.AddHttpContextAccessor();
        services.AddServiceAuthenticatedClient(
            "FileStorage",
            new Uri(baseUrl + "/"),
            forwardActingUser: true);

        services.AddScoped<IFileReferenceClient, HttpFileReferenceClient>();
        services.AddScoped<IFileReferenceReader, HttpFileReferenceClient>();
        return services;
    }

    public static string BuildHolderKey(string service, string entityType, Guid entityId, string fieldName) =>
        $"{service}:{entityType}:{entityId:N}:{fieldName}";
}
