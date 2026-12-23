using System.Net;
using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using IDCard.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IDCard.Infrastructure.Services;

/// <summary>PLAN-77 (P-6): <c>IdCard:HolderStatus</c>.</summary>
public sealed class CardHolderStatusOptions
{
    public const string SectionName = "IdCard:HolderStatus";

    /// <summary>HR.Core answers within this time, or the issue or the replacement is refused.</summary>
    public int TimeoutSeconds { get; set; } = 5;
}

/// <summary>PLAN-77 (P-6): whether an employee is in service, asked of HR.Core when a card is issued and when a replacement is asked for.</summary>
public interface ICardHolderStatusCheck
{
    Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default);
}

/// <summary>
/// PLAN-77 (P-6): HR.Core's <c>GET api/internal/employees/{id}/status</c>, with svc-idcard's token and the agency in <c>X-Tenant-ID</c>. It
/// fails closed: a timeout, a refusal, an error, an answer it cannot read or one about another employee is <see cref="CardHolderStanding.CannotRead"/>;
/// a 404 (an id that is nobody's in the agency) is <see cref="CardHolderStanding.NotInService"/>.
/// </summary>
public sealed class HrCoreEmployeeStatusClient(
    IHttpClientFactory factory,
    IOptions<CardHolderStatusOptions> options,
    ILogger<HrCoreEmployeeStatusClient> logger) : ICardHolderStatusCheck
{
    public const string HttpClientName = "HrCoreEmployeeStatus";

    public async Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"api/internal/employees/{employeeId:D}/status", UriKind.Relative));
            if (tenantId is Guid tenant)
                request.Headers.TryAddWithoutValidation(TenantIdMiddleware.HeaderName, tenant.ToString("D"));
            using var response = await factory.CreateClient(HttpClientName).SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                logger.LogWarning("IDCard: HR.Core knows no employee {EmployeeId} in the agency; no card.", employeeId);
                return CardHolderStanding.NotInService;
            }

            response.EnsureSuccessStatusCode();
            var answer = await response.Content.ReadFromJsonAsync<EmployeeStatusAnswer>(timeout.Token);
            if (answer is null || answer.EmployeeId != employeeId)
                return CardHolderStanding.CannotRead;
            return CardHolderRules.Decide(answer.Status);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "IDCard: the status of employee {EmployeeId} could not be read from HR.Core; refused.", employeeId);
            return CardHolderStanding.CannotRead;
        }
    }
}

/// <summary>PLAN-77 (P-6): the client's registration, a registration of the wiring matrix.</summary>
public static class HrCoreEmployeeStatusRegistration
{
    public static IServiceCollection AddHrCoreEmployeeStatusClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrCoreEmployeeStatusClient.HttpClientName, HrCoreEndpoint.RequireBaseUri(configuration));
        services.AddOptions<CardHolderStatusOptions>().Bind(configuration.GetSection(CardHolderStatusOptions.SectionName));
        services.AddScoped<ICardHolderStatusCheck, HrCoreEmployeeStatusClient>();
        return services;
    }
}
