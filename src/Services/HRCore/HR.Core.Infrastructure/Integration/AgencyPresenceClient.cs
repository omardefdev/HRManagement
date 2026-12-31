using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Imports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Integration;

/// <summary>PLAN-82 (P-11): what the two services received of an import. Null: the service did not answer, and nothing is guessed.</summary>
public interface IAgencyPresenceClient
{
    Task<PayrollPresence?> AskPayrollAsync(AgencyPresenceQuestion question, CancellationToken ct);

    Task<ContractsPresence?> AskContractsAsync(AgencyPresenceQuestion question, CancellationToken ct);
}

public sealed class HttpAgencyPresenceClient(IHttpClientFactory clients, ILogger<HttpAgencyPresenceClient> logger) : IAgencyPresenceClient
{
    public const string PayrollClient = "AgencyPresence.Payroll";
    public const string ContractsClient = "AgencyPresence.Contracts";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public Task<PayrollPresence?> AskPayrollAsync(AgencyPresenceQuestion question, CancellationToken ct) =>
        AskAsync<PayrollPresence>(PayrollClient, question, ct);

    public Task<ContractsPresence?> AskContractsAsync(AgencyPresenceQuestion question, CancellationToken ct) =>
        AskAsync<ContractsPresence>(ContractsClient, question, ct);

    private async Task<TAnswer?> AskAsync<TAnswer>(string clientName, AgencyPresenceQuestion question, CancellationToken ct)
        where TAnswer : class
    {
        try
        {
            var client = clients.CreateClient(clientName);
            // A service whose address the deployment does not give is one that does not answer.
            if (client.BaseAddress is null)
                return null;
            using var response = await client.PostAsJsonAsync(AgencyPresenceQuestion.Path, question, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<TAnswer>(ct);
            logger.LogWarning("{Client} answered HTTP {Status}.", clientName, (int)response.StatusCode);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "{Client} did not answer.", clientName);
            return null;
        }
    }
}

public static class AgencyPresenceClientExtensions
{
    public static IServiceCollection AddAgencyPresenceClient(this IServiceCollection services, IConfiguration configuration)
    {
        Add(HttpAgencyPresenceClient.PayrollClient, "Integration:PayrollBaseUrl");
        Add(HttpAgencyPresenceClient.ContractsClient, "Integration:HrContractsBaseUrl");
        services.AddScoped<IAgencyPresenceClient, HttpAgencyPresenceClient>();
        return services;

        void Add(string name, string key)
        {
            if (ServiceEndpoint.Optional(configuration, key) is { Length: > 0 } address)
                services.AddServiceAuthenticatedClient(name, new Uri(address + "/")).ConfigureHttpClient(c => c.Timeout = HttpAgencyPresenceClient.Timeout);
        }
    }
}
