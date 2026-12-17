using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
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
using Payroll.Application;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;
using Payroll.Web.Controllers;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-73 (P-8): Payroll's estimate route over HTTP, as a real service token reaches it (a signed JWT shaped like Keycloak's
/// client-credentials token, validated by Payroll's own <c>AddKeycloakJwtBearer</c> with Payroll's configured audience). HR.Movements' token
/// with the route's scope gets the estimate and the grades; HR.Core's (the grades' lookup's caller), HR.Movements' without the scope, a
/// user's, and one for another audience are refused. The grades' lookup policy is not widened: HR.Movements' token is refused there.
/// </summary>
public sealed class Mov073PreviewRouteHttpTests
{
    private const string Issuer = "https://sso.mov073.test/realms/hrmanagement";
    internal static readonly Guid Tenant = Guid.Parse("a0000073-0000-4000-8000-0000000000c1");
    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "mov073" };

    internal static string Token(string clientId, string audience, string? scope, bool user = false)
    {
        var claims = new List<Claim>
        {
            new("azp", user ? ServiceClientIds.Gateway : clientId),
            new("preferred_username", user ? "payroll-processor" : $"service-account-{clientId}"),
            new("sub", Guid.NewGuid().ToString("D")),
        };
        if (scope is not null)
            claims.Add(new Claim("scope", scope));
        return new JwtSecurityTokenHandler().CreateEncodedJwt(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.RsaSha256),
        });
    }

    private sealed class Only(params Type[] controllers) : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in controllers)
                feature.Controllers.Add(controller.GetTypeInfo());
        }
    }

    internal static async Task<(WebApplication App, HttpClient Client)> HostAsync(string database)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "src/Services/Payroll/Payroll.Web/appsettings.json"), optional: false);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Keycloak:Authority"] = Issuer,
            ["Keycloak:RequireHttpsMetadata"] = "false",
            ["HrAuth:BehindGateway"] = "true",
        });
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddKeycloakJwtBearer(builder.Configuration);
        builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            configuration.SigningKeys.Add(Key);
            o.Configuration = configuration;
            o.TokenValidationParameters.IssuerSigningKey = Key;
        });
        builder.Services.AddHrManagementAuthorizationPolicies();
        var tenant = new Msg040FixedTenant(Tenant);
        builder.Services.AddSingleton<ITenantContext>(tenant);
        builder.Services.AddDbContext<PayrollDbContext>(o => o.UseInMemoryDatabase(database));
        builder.Services.AddScoped<IPayrollRepository, PayrollRepository>();
        builder.Services.AddPayrollApplication();
        builder.Services.AddScoped<IPayProfileChangeEventPublisher>(_ => Moq.Mock.Of<IPayProfileChangeEventPublisher>());
        builder.Services.AddControllers()
            .ConfigureApplicationPartManager(m =>
            {
                m.ApplicationParts.Clear();
                m.ApplicationParts.Add(new AssemblyPart(typeof(MovementPayPreviewInternalController).Assembly));
                foreach (var provider in m.FeatureProviders.OfType<IApplicationFeatureProvider<ControllerFeature>>().ToList())
                    m.FeatureProviders.Remove(provider);
                m.FeatureProviders.Add(new Only(typeof(MovementPayPreviewInternalController), typeof(PayGradeLookupInternalController)));
            });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return (app, app.GetTestClient());
    }

    internal static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Payrolls_estimate_answers_HR_Movements_service_token_and_refuses_every_other_caller()
    {
        var database = $"mov073-preview-{Guid.NewGuid():N}";
        var (app, client) = await HostAsync(database);
        await using var _ = app;
        var employee = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first = new DateOnly(today.Year, today.Month, 1);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PayrollDbContext>();
            var scale = new SalaryScale { TenantId = Tenant, Code = "MOV073-S", NameAr = "سلم", EffectiveFrom = first.AddYears(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), IsActive = true };
            var g5 = new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "G5", GradeNameAr = "الخامسة", BaseSalary = 400_000m, MinSalary = 300_000m, MaxSalary = 500_000m };
            var g4 = new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "G4", GradeNameAr = "الرابعة", BaseSalary = 550_000m, MinSalary = 450_000m, MaxSalary = 650_000m };
            db.AddRange(scale, g5, g4, new EmployeePayProfile
            {
                TenantId = Tenant,
                EmployeeId = employee,
                PayGrade = g5,
                BaseSalary = 400_000m,
                EffectiveFrom = first.AddYears(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        var path = $"/api/internal/movement-pay-preview?employeeId={employee:D}&targetGradeCode=G4&effectiveDate={first:yyyy-MM-dd}";
        var movements = Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview);
        using (var ok = await GetAsync(client, path, movements))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var answer = await ok.Content.ReadFromJsonAsync<MovementPayPreviewAnswer>();
            Assert.Equal((null, "G5", 400_000m, "G4", 550_000m, 150_000m, first, (decimal?)null),
                (answer!.Refusal, answer.CurrentGradeCode, answer.CurrentBase!.Value, answer.NewGradeCode, answer.NewBase!.Value, answer.Difference!.Value,
                 answer.StartsFrom!.Value, answer.PendingAmount));
        }

        using (var grades = await GetAsync(client, "/api/internal/movement-pay-preview/grades", movements))
        {
            Assert.Equal(HttpStatusCode.OK, grades.StatusCode);
            var list = await grades.Content.ReadFromJsonAsync<List<MovementPayGradeOption>>();
            Assert.Equal(["G4", "G5"], list!.Select(g => g.GradeCode));
        }

        foreach (var (name, token, expected) in new[]
                 {
                     ("HR.Core", Token(ServiceClientIds.HrCore, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Forbidden),
                     ("HR.Core with the grades' scope", Token(ServiceClientIds.HrCore, ServiceApiAudiences.Payroll, ServiceScopes.PayrollGradesRead), HttpStatusCode.Forbidden),
                     ("Compliance", Token(ServiceClientIds.Compliance, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Forbidden),
                     ("HR.Movements without the scope", Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.HrCoreLookup), HttpStatusCode.Forbidden),
                     ("a user", Token("", ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview, user: true), HttpStatusCode.Forbidden),
                     ("another audience", Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrCore, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Unauthorized),
                 })
        {
            using var refused = await GetAsync(client, path, token);
            Assert.True(refused.StatusCode == expected, $"{name}: {(int)refused.StatusCode}");
            using var refusedGrades = await GetAsync(client, "/api/internal/movement-pay-preview/grades", token);
            Assert.True(refusedGrades.StatusCode == expected, $"{name} (grades): {(int)refusedGrades.StatusCode}");
        }

        // The grades' lookup stays HR.Core's: HR.Movements' token, even with its scope, is refused there.
        using (var lookup = await GetAsync(client, "/api/internal/pay-grades/G4",
                   Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.PayrollGradesRead)))
            Assert.Equal(HttpStatusCode.Forbidden, lookup.StatusCode);
    }

    [Fact]
    public async Task A_result_outside_the_target_grades_bounds_is_a_refusal_with_its_reason()
    {
        var database = $"mov073-bounds-{Guid.NewGuid():N}";
        var (app, client) = await HostAsync(database);
        await using var _ = app;
        var employee = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first = new DateOnly(today.Year, today.Month, 1);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PayrollDbContext>();
            var scale = new SalaryScale { TenantId = Tenant, Code = "MOV073-B", NameAr = "سلم", EffectiveFrom = first.AddYears(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), IsActive = true };
            var g5 = new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "G5", GradeNameAr = "الخامسة", BaseSalary = 400_000m, MinSalary = 300_000m, MaxSalary = 900_000m };
            var g4 = new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "G4", GradeNameAr = "الرابعة", BaseSalary = 550_000m, MinSalary = 450_000m, MaxSalary = 650_000m };
            db.AddRange(scale, g5, g4, new EmployeePayProfile
            {
                TenantId = Tenant,
                EmployeeId = employee,
                PayGrade = g5,
                BaseSalary = 700_000m,
                EffectiveFrom = first.AddYears(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        using var response = await GetAsync(client, $"/api/internal/movement-pay-preview?employeeId={employee:D}&targetGradeCode=G4&effectiveDate={first:yyyy-MM-dd}",
            Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await response.Content.ReadFromJsonAsync<MovementPayPreviewAnswer>();
        Assert.Equal(Payroll.Application.Features.PayProfileChanges.PayProfileChangeMessages.OutOfGradeBounds("G4", 450_000m, 650_000m), answer!.Refusal);
        Assert.Null(answer.NewBase);
    }
}
