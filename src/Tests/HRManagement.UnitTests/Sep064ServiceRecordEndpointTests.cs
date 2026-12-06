using System.Reflection;
using System.Security.Claims;
using HR.Core.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64 (§1, P-4): HR.Core's service record is a service-to-service endpoint of its own controller and policy — scope
/// <c>hr-core.lookup</c>, clients hr-contracts and payroll only. A user's token, another service's, or the right client without the scope is
/// refused; the lifecycle controller's policy (no Payroll) is not widened.
/// </summary>
public sealed class Sep064ServiceRecordEndpointTests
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
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("N"))
        };
        if (scope is not null)
            claims.Add(new Claim("scope", scope));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    private static ClaimsPrincipal User(params string[] roles) => new(new ClaimsIdentity(
        roles.Select(r => new Claim(ClaimTypes.Role, r))
            .Append(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()))
            .Append(new Claim("preferred_username", "hr-admin"))
            .Append(new Claim("scope", ServiceScopes.HrCoreLookup)),
        "Cookies"));

    [Theory]
    [InlineData(ServiceClientIds.HrContracts)]
    [InlineData(ServiceClientIds.Payroll)]
    public async Task The_two_settling_services_with_the_lookup_scope_pass(string client)
    {
        var result = await Auth().AuthorizeAsync(Service(client, ServiceScopes.HrCoreLookup), ServicePolicies.HrCoreServiceRecordS2S);
        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(ServiceClientIds.HrMovements)]
    [InlineData(ServiceClientIds.ItInfra)]
    [InlineData(ServiceClientIds.AuthDirectory)]
    public async Task Another_service_is_refused(string client)
    {
        var result = await Auth().AuthorizeAsync(Service(client, ServiceScopes.HrCoreLookup), ServicePolicies.HrCoreServiceRecordS2S);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task A_settling_service_without_the_scope_is_refused()
    {
        var result = await Auth().AuthorizeAsync(Service(ServiceClientIds.Payroll, ServiceScopes.HrCoreWorkflow), ServicePolicies.HrCoreServiceRecordS2S);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task A_user_is_refused_even_with_every_role()
    {
        var user = User(HrManagementRoles.Admin, HrManagementRoles.HrCore, HrManagementRoles.PayrollProcessor);
        var result = await Auth().AuthorizeAsync(user, ServicePolicies.HrCoreServiceRecordS2S);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task The_lifecycle_policy_still_admits_no_payroll()
    {
        var result = await Auth().AuthorizeAsync(Service(ServiceClientIds.Payroll, ServiceScopes.HrCoreLookup), ServicePolicies.HrCoreLifecycleS2S);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void The_endpoint_is_its_own_controller_under_the_named_policy_with_a_stance()
    {
        var type = typeof(EmployeeServiceRecordInternalController);
        Assert.Equal(ServicePolicies.HrCoreServiceRecordS2S, type.GetCustomAttribute<AuthorizeAttribute>()?.Policy);
        Assert.NotNull(type.GetCustomAttributes().FirstOrDefault(a => a.GetType().Name == "OrgScopeNotApplicableAttribute"));
        var get = type.GetMethod(nameof(EmployeeServiceRecordInternalController.Get))!;
        Assert.Equal("{employeeId:guid}/service-record", get.GetCustomAttribute<HttpGetAttribute>()?.Template);
        Assert.DoesNotContain(type.GetMethods(), m => m.GetCustomAttributes().Any(a => a is HttpPostAttribute or HttpPutAttribute or HttpDeleteAttribute));
    }
}

/// <summary>PLAN-64 (§1, P-4): the service record's episodes, interruptions and the start a settlement counts from.</summary>
public sealed class Sep064ServiceRecordRulesTests
{
    private static ServiceRecordEntry Record(string start, string? end = null, bool marker = false, int createdOrder = 0) =>
        new(DateOnly.Parse(start), end is null ? null : DateOnly.Parse(end), marker, new DateTime(2020, 1, 1).AddMinutes(createdOrder));

    [Fact]
    public void Someone_never_separated_counts_from_the_earlier_of_the_hire_and_the_first_record()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), DateOnly.Parse("2025-01-01"),
            [Record("2006-03-01"), Record("2025-01-01")], DateOnly.Parse("2026-05-20"));
        Assert.Equal(DateOnly.Parse("2006-03-01"), dto.FirstAppointmentDate);
        Assert.Null(dto.CurrentEpisodeStart);
        Assert.Equal(DateOnly.Parse("2006-03-01"), dto.ServiceStart);
        Assert.Empty(dto.Interruptions);
    }

    [Fact]
    public void A_hire_date_earlier_than_every_record_wins()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), DateOnly.Parse("2005-09-01"), [Record("2006-03-01")], null);
        Assert.Equal(DateOnly.Parse("2005-09-01"), dto.ServiceStart);
    }

    [Fact]
    public void A_rehired_employee_counts_his_current_episode_only()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), DateOnly.Parse("2010-01-01"),
        [
            Record("2010-01-01", createdOrder: 1),
            Record("2020-06-30", marker: true, createdOrder: 2),
            Record("2022-02-01", createdOrder: 3),
        ], DateOnly.Parse("2026-10-15"));
        Assert.Equal(DateOnly.Parse("2022-02-01"), dto.CurrentEpisodeStart);
        Assert.Equal(DateOnly.Parse("2022-02-01"), dto.ServiceStart);
    }

    [Fact]
    public void The_separation_being_settled_does_not_close_its_own_episode()
    {
        // After the saga completed, HR.Core holds this separation's marker on the effective date: as of that date it is not counted.
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), DateOnly.Parse("2015-04-01"),
        [
            Record("2015-04-01", createdOrder: 1),
            Record("2026-09-20", marker: true, createdOrder: 2),
        ], DateOnly.Parse("2026-09-20"));
        Assert.Null(dto.CurrentEpisodeStart);
        Assert.Equal(DateOnly.Parse("2015-04-01"), dto.ServiceStart);
    }

    [Fact]
    public void A_gap_between_two_records_is_an_interruption()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), DateOnly.Parse("2010-01-01"),
            [Record("2010-01-01", "2012-12-31"), Record("2013-03-01")], null);
        var gap = Assert.Single(dto.Interruptions);
        Assert.Equal(DateOnly.Parse("2013-01-01"), gap.From);
        Assert.Equal(DateOnly.Parse("2013-02-28"), gap.To);
        Assert.Equal(59, dto.InterruptionDays);
    }

    [Fact]
    public void An_open_record_covers_every_later_day()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), null, [Record("2010-01-01"), Record("2015-01-01", "2015-06-30"), Record("2016-01-01")], null);
        Assert.Empty(dto.Interruptions);
    }

    [Fact]
    public void A_marker_is_recognised_by_its_title_or_its_note()
    {
        Assert.True(ServiceRecordRules.IsEndOfServiceEntry("إنهاء خدمة", null));
        Assert.True(ServiceRecordRules.IsEndOfServiceEntry("x", "SeparationCompleted Type=Resignation At=2026-01-01"));
        Assert.False(ServiceRecordRules.IsEndOfServiceEntry("تعيين", "سجل وظيفي"));
    }

    [Fact]
    public void No_date_at_all_gives_no_start()
    {
        var dto = ServiceRecordRules.Build(Guid.NewGuid(), null, [], null);
        Assert.Null(dto.ServiceStart);
    }
}
