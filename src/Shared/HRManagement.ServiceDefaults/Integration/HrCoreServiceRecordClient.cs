using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.SharedKernel.Employment;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults.Integration;

/// <summary>PLAN-64 (§1, P-4): an employee's service record from HR.Core (<c>GET api/internal/employees/{id}/service-record</c>).</summary>
public interface IHrCoreServiceRecordClient
{
    /// <summary>The record, or a refusal that names why it could not be read (D-S2S-4: a check that cannot answer refuses).</summary>
    Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default);

    /// <summary>
    /// PLAN-71 (P-5): a page of the employees in service of the agency in the caller's flow (<c>GET api/internal/employees/in-service</c>),
    /// or the reason it could not be read. A job reads every page before it acts; one page that fails fails the agency's run.
    /// </summary>
    Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default) =>
        Task.FromResult(InServiceLookup.Refused(HrCoreServiceRecordClient.UnavailableMessage));
}

/// <summary>A page of an agency's employees in service, or the reason it could not be read.</summary>
public sealed record InServiceLookup(InServiceEmployeesPage? Page, string? Error)
{
    public static InServiceLookup Refused(string error) => new(null, error);
}

/// <summary>The record, or the reason it could not be read.</summary>
public sealed record ServiceRecordLookup(ServiceRecordDto? Record, string? Error)
{
    public static ServiceRecordLookup Refused(string error) => new(null, error);
}

public sealed class HrCoreServiceRecordClient(IHttpClientFactory httpClientFactory) : IHrCoreServiceRecordClient
{
    public const string HttpClientName = "HrCoreServiceRecord";
    public const string UnavailableMessage = "تعذّر قراءة سجل الخدمة من الموارد البشرية الأساسية — لم يُنفَّذ شيء";
    public const string NotFoundMessage = "الموظف غير موجود في الموارد البشرية الأساسية — لا سجل خدمة";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        if (client.BaseAddress is null)
            throw new InvalidOperationException($"{HttpClientName} has no base address; register it with {nameof(HrCoreEndpoint)} ({HrCoreEndpoint.Key}).");

        var path = $"api/internal/employees/{employeeId:D}/service-record";
        if (asOf is DateOnly date)
            path += "?asOf=" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        try
        {
            using var response = await client.GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return ServiceRecordLookup.Refused(NotFoundMessage);
            if (!response.IsSuccessStatusCode)
                return ServiceRecordLookup.Refused($"{UnavailableMessage} ({(int)response.StatusCode})");
            var record = await response.Content.ReadFromJsonAsync<ServiceRecordDto>(JsonOptions, ct);
            return record is null ? ServiceRecordLookup.Refused(UnavailableMessage) : new ServiceRecordLookup(record, null);
        }
        catch (HttpRequestException)
        {
            return ServiceRecordLookup.Refused(UnavailableMessage);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ServiceRecordLookup.Refused(UnavailableMessage);
        }
        catch (JsonException)
        {
            return ServiceRecordLookup.Refused(UnavailableMessage);
        }
    }

    public async Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        if (client.BaseAddress is null)
            throw new InvalidOperationException($"{HttpClientName} has no base address; register it with {nameof(HrCoreEndpoint)} ({HrCoreEndpoint.Key}).");

        var path = string.Create(CultureInfo.InvariantCulture, $"api/internal/employees/in-service?skip={Math.Max(0, skip)}&take={Math.Max(1, take)}");
        try
        {
            using var response = await client.GetAsync(path, ct);
            if (!response.IsSuccessStatusCode)
                return InServiceLookup.Refused($"{UnavailableMessage} ({(int)response.StatusCode})");
            var page = await response.Content.ReadFromJsonAsync<InServiceEmployeesPage>(JsonOptions, ct);
            return page is null ? InServiceLookup.Refused(UnavailableMessage) : new InServiceLookup(page, null);
        }
        catch (HttpRequestException)
        {
            return InServiceLookup.Refused(UnavailableMessage);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return InServiceLookup.Refused(UnavailableMessage);
        }
        catch (JsonException)
        {
            return InServiceLookup.Refused(UnavailableMessage);
        }
    }
}

/// <summary>The client of a host with no configuration (unit tests of an infrastructure): it refuses, as an unreachable HR.Core does.</summary>
public sealed class UnavailableHrCoreServiceRecordClient : IHrCoreServiceRecordClient
{
    public Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default) =>
        Task.FromResult(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.UnavailableMessage));
}

public static class HrCoreServiceRecordClientExtensions
{
    /// <summary>The S2S client of HR.Core's service record (scope <c>hr-core.lookup</c>; the URL is required, PLAN-37).</summary>
    public static IServiceCollection AddHrCoreServiceRecordClient(this IServiceCollection services, IConfiguration? configuration)
    {
        if (configuration is null)
        {
            services.AddScoped<IHrCoreServiceRecordClient, UnavailableHrCoreServiceRecordClient>();
            return services;
        }

        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrCoreServiceRecordClient.HttpClientName, HrCoreEndpoint.RequireBaseUri(configuration));
        services.AddScoped<IHrCoreServiceRecordClient, HrCoreServiceRecordClient>();
        return services;
    }
}
