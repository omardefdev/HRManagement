using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// A page's POST takes the form token from the shared filter, which leaves every <c>[ApiController]</c> out. So each write of an API
/// controller carries its own protection against a request from another site, on the action or its class:
/// <see cref="ValidateRequestOriginAntiForgeryAttribute"/>, or the token (<see cref="ValidateAntiForgeryTokenAttribute"/>). No list of
/// exceptions: a controller for services alone takes the attribute too, which a service passes. CodeQL reads the same rule
/// (<c>cs/web/missing-token-validation</c>), for a POST only.
/// </summary>
public sealed class ApiWritesRefuseOtherSitesTests
{
    public static IReadOnlyList<string> Violations(IEnumerable<ActionInfo> actions) =>
        actions.Where(a => a.IsWrite && a.Controller.IsDefined(typeof(ApiControllerAttribute), inherit: true))
            .Where(a => !IsProtected(a.Method) && !IsProtected(a.Controller))
            .Select(a => $"{a.Service}:{a.Key}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static bool IsProtected(System.Reflection.MemberInfo member) =>
        member.IsDefined(typeof(ValidateRequestOriginAntiForgeryAttribute), inherit: true)
        || member.IsDefined(typeof(ValidateAntiForgeryTokenAttribute), inherit: true);

    [Fact]
    public void Every_api_write_refuses_a_request_from_another_site()
    {
        var writes = ActionCatalog.Actions.Count(a => a.IsWrite && a.Controller.IsDefined(typeof(ApiControllerAttribute), inherit: true));
        Assert.True(writes > 100, $"only {writes} API writes were read: the guard is not looking");

        var violations = Violations(ActionCatalog.Actions);
        Assert.True(violations.Count == 0, "No protection against a request from another site:\n" + string.Join("\n", violations));
    }

    [ApiController]
    private sealed class OpenApiController : ControllerBase
    {
        [HttpPut]
        public IActionResult Save() => Ok();

        [HttpGet]
        public IActionResult Read() => Ok();
    }

    [ApiController]
    [ValidateRequestOriginAntiForgery]
    private sealed class OriginApiController : ControllerBase
    {
        [HttpDelete]
        public IActionResult Remove() => Ok();
    }

    [ApiController]
    private sealed class TokenApiController : ControllerBase
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Save() => Ok();
    }

    [Fact]
    public void The_guard_sees_an_open_write_and_passes_the_two_protections()
    {
        Assert.Equal(["sample:OpenApi.Save"], Violations(ActionCatalog.Read("sample", [typeof(OpenApiController)])));
        Assert.Empty(Violations(ActionCatalog.Read("sample", [typeof(OriginApiController), typeof(TokenApiController)])));
    }
}
