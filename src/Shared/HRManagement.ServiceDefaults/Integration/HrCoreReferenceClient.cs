using System.Globalization;
using System.Net;
using HRManagement.ServiceDefaults.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults.Integration;

/// <summary>What HR.Core's reference answers for a code of a kind.</summary>
public enum ReferenceCodeAnswer
{
    /// <summary>200: an active entry of the caller's agency (or the national set it reads).</summary>
    InReference = 0,

    /// <summary>404: no active entry.</summary>
    NotInReference = 1,

    /// <summary>Anything else — another status, a timeout, a network failure: the caller refuses (D-S2S-4).</summary>
    Unavailable = 2
}

/// <summary>
/// PLAN-84 (P-5): one question to HR.Core's reference — is this code of this kind in it — asked as
/// <c>GET api/lookup/reference-data/{kind}/{code}</c> (the lookup the pickers use; scope <c>hr-core.lookup</c>). The agency travels with
/// the call (<c>ForwardTenantHandler</c>).
/// </summary>
public interface IHrCoreReferenceClient
{
    Task<ReferenceCodeAnswer> CheckAsync(string kind, string code, CancellationToken ct = default);

    /// <summary>PLAN-85 (P-5): is the code in force on <paramref name="asOf"/>, both ends of its dates included.</summary>
    Task<ReferenceCodeAnswer> CheckAsync(string kind, string code, DateOnly asOf, CancellationToken ct = default) => CheckAsync(kind, code, ct);
}

public sealed class HrCoreReferenceClient(IHttpClientFactory httpClientFactory) : IHrCoreReferenceClient
{
    public const string HttpClientName = "HrCoreReference";

    /// <summary>The path of the question; kind and code are escaped (a code is data a user typed).</summary>
    public static string PathFor(string kind, string code) =>
        $"api/lookup/reference-data/{Uri.EscapeDataString(kind)}/{Uri.EscapeDataString(code)}";

    public Task<ReferenceCodeAnswer> CheckAsync(string kind, string code, CancellationToken ct = default) => AskAsync(kind, code, null, ct);

    public Task<ReferenceCodeAnswer> CheckAsync(string kind, string code, DateOnly asOf, CancellationToken ct = default) => AskAsync(kind, code, asOf, ct);

    private async Task<ReferenceCodeAnswer> AskAsync(string kind, string code, DateOnly? asOf, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(code))
            return ReferenceCodeAnswer.NotInReference;

        var client = httpClientFactory.CreateClient(HttpClientName);
        if (client.BaseAddress is null)
            throw new InvalidOperationException($"{HttpClientName} has no base address; register it with {nameof(HrCoreEndpoint)} ({HrCoreEndpoint.Key}).");

        try
        {
            var day = asOf?.ToString(HrLocalTime.DateInputFormat, CultureInfo.InvariantCulture);
            using var response = await client.GetAsync(PathFor(kind.Trim(), code.Trim()) + (day is null ? null : "?asOf=" + day), ct);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => ReferenceCodeAnswer.InReference,
                HttpStatusCode.NotFound => ReferenceCodeAnswer.NotInReference,
                _ => ReferenceCodeAnswer.Unavailable
            };
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // A network failure, a timeout, the resilience pipeline's open breaker or rejected timeout, a token the identity provider
            // refused: HR.Core could not be asked, and the caller refuses (D-84-3). Only the caller's own cancellation propagates.
            return ReferenceCodeAnswer.Unavailable;
        }
    }
}

/// <summary>The client of a host with no configuration: it cannot ask, as an unreachable HR.Core cannot.</summary>
public sealed class UnavailableHrCoreReferenceClient : IHrCoreReferenceClient
{
    public Task<ReferenceCodeAnswer> CheckAsync(string kind, string code, CancellationToken ct = default) =>
        Task.FromResult(ReferenceCodeAnswer.Unavailable);
}

public static class HrCoreReferenceClientExtensions
{
    /// <summary>The S2S client of HR.Core's reference lookup (scope <c>hr-core.lookup</c>; the URL is required, PLAN-37).</summary>
    public static IServiceCollection AddHrCoreReferenceClient(this IServiceCollection services, IConfiguration? configuration)
    {
        if (configuration is null)
        {
            services.AddScoped<IHrCoreReferenceClient, UnavailableHrCoreReferenceClient>();
            return services;
        }

        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrCoreReferenceClient.HttpClientName, HrCoreEndpoint.RequireBaseUri(configuration));
        services.AddScoped<IHrCoreReferenceClient, HrCoreReferenceClient>();
        return services;
    }
}
