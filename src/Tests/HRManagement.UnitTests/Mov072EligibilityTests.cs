using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using HR.Contracts.Web.Controllers;
using HR.Core.Web.Controllers;
using HR.Movements.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-72 (§2, P-6, D-72-3, D-72-4): the employee's eligibility from its owners. The two service routes each have a policy of
/// their own that admits HR.Movements alone (every other service and every user is refused, and no older policy is widened);
/// D-72-3 maps every status; the client asks both owners at each decision, with no cache, and every failure refuses.
/// </summary>
public sealed class Mov072EligibilityTests
{
    private static IAuthorizationService Auth()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHrManagementAuthorizationPolicies();
        return services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    private static ClaimsPrincipal Service(string clientId, string? scope)
    {
        var claims = new List<Claim>
        {
            new("preferred_username", $"service-account-{clientId}"),
            new("azp", clientId),
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("N")),
        };
        if (scope is not null)
            claims.Add(new Claim("scope", scope));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    private static ClaimsPrincipal User(params string[] roles) => new(new ClaimsIdentity(
        roles.Select(r => new Claim(ClaimTypes.Role, r))
            .Append(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()))
            .Append(new Claim("preferred_username", "hr-admin"))
            .Append(new Claim("scope", $"{ServiceScopes.HrCoreLookup} {ServiceScopes.HrContractsLookup}")),
        "Cookies"));

    public static TheoryData<string, string> Routes() => new()
    {
        { ServicePolicies.HrCoreMovementEligibilityS2S, ServiceScopes.HrCoreLookup },
        { ServicePolicies.ContractsOpenSeparationS2S, ServiceScopes.HrContractsLookup },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task HR_Movements_with_its_scope_passes_and_every_other_service_is_refused(string policy, string scope)
    {
        var auth = Auth();
        Assert.True((await auth.AuthorizeAsync(Service(ServiceClientIds.HrMovements, scope), policy)).Succeeded);
        foreach (var other in ServiceClientIds.All.Where(c => c != ServiceClientIds.HrMovements).Append(ServiceClientIds.Gateway))
            Assert.False((await auth.AuthorizeAsync(Service(other, scope), policy)).Succeeded, other);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task HR_Movements_without_the_routes_scope_and_any_user_are_refused(string policy, string scope)
    {
        var auth = Auth();
        var wrongScope = scope == ServiceScopes.HrCoreLookup ? ServiceScopes.HrContractsLookup : ServiceScopes.HrCoreLookup;
        Assert.False((await auth.AuthorizeAsync(Service(ServiceClientIds.HrMovements, wrongScope), policy)).Succeeded);
        Assert.False((await auth.AuthorizeAsync(Service(ServiceClientIds.HrMovements, null), policy)).Succeeded);
        Assert.False((await auth.AuthorizeAsync(User(HrManagementRoles.Admin, HrManagementRoles.HrCore, HrManagementRoles.HrMovements), policy)).Succeeded);
    }

    [Fact]
    public async Task No_older_policy_was_widened()
    {
        var auth = Auth();
        // The service record stays HR.Contracts' and Payroll's; the lifecycle flags admit no new client.
        Assert.False((await auth.AuthorizeAsync(Service(ServiceClientIds.HrMovements, ServiceScopes.HrCoreLookup), ServicePolicies.HrCoreServiceRecordS2S)).Succeeded);
        Assert.False((await auth.AuthorizeAsync(Service(ServiceClientIds.Payroll, ServiceScopes.HrCoreLookup), ServicePolicies.HrCoreLifecycleS2S)).Succeeded);
    }

    [Theory]
    [InlineData(typeof(EmployeeMovementEligibilityInternalController), ServicePolicies.HrCoreMovementEligibilityS2S, "{employeeId:guid}/movement-eligibility")]
    [InlineData(typeof(EmployeeSeparationInternalController), ServicePolicies.ContractsOpenSeparationS2S, "{employeeId:guid}/open-separation")]
    // PLAN-74 (P-5, P-6): the promotion's vacancy, beside the eligibility under its policy.
    [InlineData(typeof(PromotionVacancyInternalController), ServicePolicies.HrCoreMovementEligibilityS2S, "{employeeId:guid}/promotion-vacancy")]
    public void Each_route_is_its_own_read_only_controller_under_its_policy_with_a_stance(Type controller, string policy, string template)
    {
        Assert.Equal(policy, controller.GetCustomAttribute<AuthorizeAttribute>()?.Policy);
        Assert.Equal("api/internal/employees", controller.GetCustomAttribute<RouteAttribute>()?.Template);
        Assert.Contains(controller.GetCustomAttributes(), a => a.GetType().Name == "OrgScopeNotApplicableAttribute");
        var get = Assert.Single(controller.GetMethods(), m => m.GetCustomAttribute<HttpGetAttribute>() is not null);
        Assert.Equal(template, get.GetCustomAttribute<HttpGetAttribute>()!.Template);
        Assert.DoesNotContain(controller.GetMethods(), m => m.GetCustomAttributes().Any(a => a is HttpPostAttribute or HttpPutAttribute or HttpDeleteAttribute));
    }

    public static TheoryData<EmploymentStatus, string?, bool> Statuses() => new()
    {
        { EmploymentStatus.Active, null, false },
        { EmploymentStatus.OnLeave, null, true },
        { EmploymentStatus.Seconded, null, false },
        { EmploymentStatus.PendingActivation, null, false },
        { EmploymentStatus.Suspended, EmployeeMovementStatusRules.Suspended, false },
        { EmploymentStatus.Terminated, EmployeeMovementStatusRules.Separated, false },
        { EmploymentStatus.Retired, EmployeeMovementStatusRules.Separated, false },
        { EmploymentStatus.Resigned, EmployeeMovementStatusRules.Separated, false },
        { EmploymentStatus.Deceased, EmployeeMovementStatusRules.Separated, false },
        { EmploymentStatus.Merged, EmployeeMovementStatusRules.Separated, false },
        { EmploymentStatus.Anonymized, EmployeeMovementStatusRules.Separated, false },
    };

    [Theory]
    [MemberData(nameof(Statuses))]
    public void Every_status_follows_D72_3(EmploymentStatus status, string? reason, bool onLeave)
    {
        var answer = EmployeeMovementStatusRules.Answer(Guid.NewGuid(), status);
        Assert.Equal(reason, answer.StopReason);
        Assert.Equal(reason is not null, answer.StopsMovement);
        Assert.Equal(onLeave, answer.OnLeave);
        Assert.Equal(status.ToString(), answer.Status);
    }

    [Fact]
    public void The_status_table_covers_every_status()
    {
        var covered = Statuses().Select(row => (EmploymentStatus)row[0]).ToHashSet();
        Assert.Equal(Enum.GetValues<EmploymentStatus>().ToHashSet(), covered);
    }

    // ---- The client: both owners at every decision, no cache, any failure refuses ----

    private sealed class Owner(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return answer(request, cancellationToken);
        }
    }

    private sealed class Factory(Owner core, Owner contracts) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => name switch
        {
            HrCoreMovementEligibilityClient.HttpClientName => new HttpClient(core, false) { BaseAddress = new Uri("http://hr-core-web:8080/") },
            HrContractsOpenSeparationClient.HttpClientName => new HttpClient(contracts, false) { BaseAddress = new Uri("http://hr-contracts-web:8080/") },
            _ => throw new InvalidOperationException(name),
        };
    }

    private static Owner Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));

    private static string Core(Guid id, string status, bool stops, string? reason, bool onLeave) =>
        $$"""{"employeeId":"{{id}}","status":"{{status}}","stopsMovement":{{(stops ? "true" : "false")}},"stopReason":{{(reason is null ? "null" : $"\"{reason}\"")}},"onLeave":{{(onLeave ? "true" : "false")}}}""";

    private static string Contracts(Guid id, bool open) =>
        $$"""{"employeeId":"{{id}}","hasOpenSeparation":{{(open ? "true" : "false")}},"separationRecordId":{{(open ? $"\"{Guid.NewGuid()}\"" : "null")}}}""";

    private static EmployeeMovementEligibilityCheck Check(Owner core, Owner contracts, int timeoutSeconds = 5)
    {
        var factory = new Factory(core, contracts);
        return new EmployeeMovementEligibilityCheck(
            new HrCoreMovementEligibilityClient(factory), new HrContractsOpenSeparationClient(factory),
            Options.Create(new MovementEligibilityOptions { TimeoutSeconds = timeoutSeconds }));
    }

    [Fact]
    public async Task An_active_employee_with_no_open_separation_is_movable_and_both_owners_are_asked_every_time()
    {
        var id = Guid.NewGuid();
        var core = Json(Core(id, "Active", false, null, false));
        var contracts = Json(Contracts(id, false));
        var check = Check(core, contracts);

        var first = await check.CheckAsync(id);
        var second = await check.CheckAsync(id);

        Assert.True(first.Allowed);
        Assert.Empty(first.Notices);
        Assert.True(second.Allowed);
        Assert.Equal((2, 2), (core.Calls, contracts.Calls));
    }

    [Fact]
    public async Task Each_owner_answer_becomes_its_reason_or_notice()
    {
        var id = Guid.NewGuid();
        var separated = await Check(Json(Core(id, "Retired", true, "Separated", false)), Json(Contracts(id, false))).CheckAsync(id);
        Assert.Equal([EmployeeMovementEligibility.Separated], separated.Reasons);
        Assert.False(separated.Allowed);

        var suspended = await Check(Json(Core(id, "Suspended", true, "Suspended", false)), Json(Contracts(id, false))).CheckAsync(id);
        Assert.Equal([EmployeeMovementEligibility.Suspended], suspended.Reasons);

        var open = await Check(Json(Core(id, "Active", false, null, false)), Json(Contracts(id, true))).CheckAsync(id);
        Assert.Equal([EmployeeMovementEligibility.OpenSeparation], open.Reasons);

        var both = await Check(Json(Core(id, "Suspended", true, "Suspended", false)), Json(Contracts(id, true))).CheckAsync(id);
        Assert.Equal([EmployeeMovementEligibility.Suspended, EmployeeMovementEligibility.OpenSeparation], both.Reasons);

        var leave = await Check(Json(Core(id, "OnLeave", false, null, true)), Json(Contracts(id, false))).CheckAsync(id);
        Assert.True(leave.Allowed);
        Assert.Equal([EmployeeMovementEligibility.OnLeaveNotice], leave.Notices);
    }

    public static TheoryData<string> Failures() => new()
    {
        "core-500", "core-403", "core-404", "contracts-401", "contracts-503", "core-not-json", "contracts-empty",
        "core-another-employee", "core-unknown-reason", "core-throws", "contracts-timeout",
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Any_failure_of_either_owner_refuses_with_the_status_unreadable(string failure)
    {
        var id = Guid.NewGuid();
        var goodCore = Core(id, "Active", false, null, false);
        var goodContracts = Contracts(id, false);
        var (core, contracts) = failure switch
        {
            "core-500" => (Json("{}", HttpStatusCode.InternalServerError), Json(goodContracts)),
            "core-403" => (Json("{}", HttpStatusCode.Forbidden), Json(goodContracts)),
            "core-404" => (Json("{}", HttpStatusCode.NotFound), Json(goodContracts)),
            "contracts-401" => (Json(goodCore), Json("{}", HttpStatusCode.Unauthorized)),
            "contracts-503" => (Json(goodCore), Json("{}", HttpStatusCode.ServiceUnavailable)),
            "core-not-json" => (Json("<html>gateway</html>"), Json(goodContracts)),
            "contracts-empty" => (Json(goodCore), Json("null")),
            "core-another-employee" => (Json(Core(Guid.NewGuid(), "Active", false, null, false)), Json(goodContracts)),
            "core-unknown-reason" => (Json(Core(id, "Active", true, "Something", false)), Json(goodContracts)),
            "core-throws" => (new Owner((_, _) => throw new HttpRequestException("connection refused")), Json(goodContracts)),
            _ => (Json(goodCore), new Owner(async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            })),
        };

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var answer = await Check(core, contracts, timeoutSeconds: 1).CheckAsync(id);

        Assert.False(answer.Allowed);
        Assert.Equal([EmployeeMovementEligibility.Unreadable], answer.Reasons);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{failure} took {watch.Elapsed}");
    }

    [Fact]
    public void The_timeout_defaults_to_five_seconds_and_the_settings_are_named()
    {
        Assert.Equal(5, new MovementEligibilityOptions().TimeoutSeconds);
        Assert.Equal("Movements:Eligibility", MovementEligibilityOptions.SectionName);
        Assert.Equal("تعذّر التحقق من حالة الموظف", EmployeeMovementEligibility.Unreadable);
    }
}
