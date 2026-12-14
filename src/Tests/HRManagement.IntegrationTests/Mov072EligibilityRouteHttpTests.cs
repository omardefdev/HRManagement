using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HR.Contracts.Web.Controllers;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-72 (P-6): the two service routes over HTTP, as a real service token reaches them — a signed JWT shaped like Keycloak's
/// client-credentials token (azp, preferred_username, scope, aud), validated by the services' own <c>AddKeycloakJwtBearer</c> with
/// each service's own configured audience (HR.Contracts' <c>ServiceIdentity:ApiAudience</c> read from its appsettings.json), then
/// the named policy and the controller. HR.Movements' token with the route's scope and audience passes and gets the owner's answer;
/// another service's token, HR.Movements' token without the scope or for another audience, and a user's token are refused.
/// </summary>
public sealed class Mov072EligibilityRouteHttpTests
{
    private const string Issuer = "https://sso.mov072.test/realms/hrmanagement";
    private static readonly Guid Tenant = Guid.Parse("a0000072-0000-4000-8000-0000000000c1");
    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "mov072" };

    private static string Token(string clientId, string audience, string? scope, bool user = false)
    {
        var claims = new List<Claim>
        {
            new("azp", user ? ServiceClientIds.Gateway : clientId),
            new("preferred_username", user ? "hr-admin" : $"service-account-{clientId}"),
            new("sub", Guid.NewGuid().ToString("D")),
        };
        if (scope is not null)
            claims.Add(new Claim("scope", scope));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.RsaSha256),
        };
        return new JwtSecurityTokenHandler().CreateEncodedJwt(descriptor);
    }

    private sealed class Only(Type controller) : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature) =>
            feature.Controllers.Add(controller.GetTypeInfo());
    }

    private static async Task<(WebApplication App, HttpClient Client)> HostAsync(Type controller, string appsettings, Action<IServiceCollection> data)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, appsettings), optional: false);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Keycloak:Authority"] = Issuer,
            ["Keycloak:RequireHttpsMetadata"] = "false",
            ["HrAuth:BehindGateway"] = "true",
        });
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddKeycloakJwtBearer(builder.Configuration);
        builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            // The realm's signing key without its discovery document: the validation itself is the services' own.
            var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            configuration.SigningKeys.Add(Key);
            o.Configuration = configuration;
            o.TokenValidationParameters.IssuerSigningKey = Key;
        });
        builder.Services.AddHrManagementAuthorizationPolicies();
        builder.Services.AddSingleton<ITenantContext>(new Msg040FixedTenant(Tenant));
        data(builder.Services);
        builder.Services.AddControllers()
            .ConfigureApplicationPartManager(m =>
            {
                m.ApplicationParts.Clear();
                m.ApplicationParts.Add(new AssemblyPart(controller.Assembly));
                foreach (var provider in m.FeatureProviders.OfType<IApplicationFeatureProvider<ControllerFeature>>().ToList())
                    m.FeatureProviders.Remove(provider);
                m.FeatureProviders.Add(new Only(controller));
            });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return (app, app.GetTestClient());
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task HR_Cores_movement_eligibility_answers_HR_Movements_service_token_and_refuses_the_others()
    {
        var database = $"mov072-core-{Guid.NewGuid():N}";
        var suspended = Guid.NewGuid();
        var (app, client) = await HostAsync(
            typeof(EmployeeMovementEligibilityInternalController),
            "src/Services/HRCore/HR.Core.Web/appsettings.json",
            s => s.AddDbContext<HRCoreDbContext>(o => o.UseInMemoryDatabase(database)));
        await using var _ = app;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();
            db.Employees.Add(new Employee { Id = suspended, TenantId = Tenant, FullName = "M", NationalId = "M072-1", CurrentStatus = EmploymentStatus.Suspended });
            await db.SaveChangesAsync();
        }

        var path = $"/api/internal/employees/{suspended:D}/movement-eligibility";
        var movements = Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrCore, ServiceScopes.HrCoreLookup);
        using (var ok = await GetAsync(client, path, movements))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var answer = await ok.Content.ReadFromJsonAsync<EmployeeMovementStatusAnswer>();
            Assert.Equal(new EmployeeMovementStatusAnswer(suspended, "Suspended", true, EmployeeMovementStatusRules.Suspended, false), answer);
        }

        using (var missing = await GetAsync(client, $"/api/internal/employees/{Guid.NewGuid():D}/movement-eligibility", movements))
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using (var contracts = await GetAsync(client, path, Token(ServiceClientIds.HrContracts, ServiceApiAudiences.HrCore, ServiceScopes.HrCoreLookup)))
            Assert.Equal(HttpStatusCode.Forbidden, contracts.StatusCode);
        using (var noScope = await GetAsync(client, path, Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrCore, ServiceScopes.HrContractsLookup)))
            Assert.Equal(HttpStatusCode.Forbidden, noScope.StatusCode);
        using (var user = await GetAsync(client, path, Token("", ServiceApiAudiences.HrCore, ServiceScopes.HrCoreLookup, user: true)))
            Assert.Equal(HttpStatusCode.Forbidden, user.StatusCode);
        using (var otherAudience = await GetAsync(client, path, Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrContracts, ServiceScopes.HrCoreLookup)))
            Assert.Equal(HttpStatusCode.Unauthorized, otherAudience.StatusCode);
    }

    [Fact]
    public async Task HR_Contracts_open_separation_answers_HR_Movements_service_token_for_its_audience_and_refuses_the_others()
    {
        var database = $"mov072-contracts-{Guid.NewGuid():N}";
        var leaving = Guid.NewGuid();
        var completed = Guid.NewGuid();
        var (app, client) = await HostAsync(
            typeof(EmployeeSeparationInternalController),
            "src/Services/HRContracts/HR.Contracts.Web/appsettings.json",
            s =>
            {
                s.AddDbContext<ContractsDbContext>(o => o.UseInMemoryDatabase(database));
                s.AddScoped<IContractsRepository, ContractsRepository>();
            });
        await using var _ = app;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
            db.SeparationRecords.Add(Separation(leaving, SeparationStatus.PendingApproval));
            db.SeparationRecords.Add(Separation(completed, SeparationStatus.Completed));
            await db.SaveChangesAsync();
        }

        var movements = Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrContracts, ServiceScopes.HrContractsLookup);
        foreach (var (employee, open) in new[] { (leaving, true), (completed, false), (Guid.NewGuid(), false) })
        {
            using var response = await GetAsync(client, $"/api/internal/employees/{employee:D}/open-separation", movements);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var answer = await response.Content.ReadFromJsonAsync<OpenSeparationAnswer>();
            Assert.Equal((employee, open), (answer!.EmployeeId, answer.HasOpenSeparation));
        }

        var path = $"/api/internal/employees/{leaving:D}/open-separation";
        using (var payroll = await GetAsync(client, path, Token(ServiceClientIds.Payroll, ServiceApiAudiences.HrContracts, ServiceScopes.HrContractsLookup)))
            Assert.Equal(HttpStatusCode.Forbidden, payroll.StatusCode);
        using (var noScope = await GetAsync(client, path, Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrContracts, ServiceScopes.HrCoreLookup)))
            Assert.Equal(HttpStatusCode.Forbidden, noScope.StatusCode);
        using (var user = await GetAsync(client, path, Token("", ServiceApiAudiences.HrContracts, ServiceScopes.HrContractsLookup, user: true)))
            Assert.Equal(HttpStatusCode.Forbidden, user.StatusCode);
        // HR.Movements' token for HR.Core's audience does not open HR.Contracts.
        using (var hrCoreAudience = await GetAsync(client, path, Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrCore, ServiceScopes.HrContractsLookup)))
            Assert.Equal(HttpStatusCode.Unauthorized, hrCoreAudience.StatusCode);
    }

    private static SeparationRecord Separation(Guid employee, SeparationStatus status)
    {
        var record = new SeparationRecord { EmployeeId = employee, TenantId = Tenant };
        typeof(SeparationRecord).GetProperty(nameof(SeparationRecord.Status))!.SetValue(record, status);
        return record;
    }
}
