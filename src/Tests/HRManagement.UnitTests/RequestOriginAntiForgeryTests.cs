using HR.Core.Infrastructure.Services.Recruitment;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// The CodeQL baseline's findings of 2027-01: an API write a browser sent from another site is refused, a request value cannot start a
/// log line of its own, and the offers' log names a code instead of a message that holds salary bounds.
/// </summary>
public sealed class RequestOriginAntiForgeryTests
{
    private const string Host = "hr.example.test";

    private static AuthorizationFilterContext Context(
        string method, string? fetchSite = null, string? origin = null, string? forwardedHost = null, string host = Host, string? corsOrigin = null)
    {
        var settings = new Dictionary<string, string?>();
        if (corsOrigin is not null)
            settings["Cors:AllowedOrigins:0"] = corsOrigin;
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
                .BuildServiceProvider()
        };
        http.Request.Method = method;
        http.Request.Host = new HostString(host);
        if (fetchSite is not null) http.Request.Headers["Sec-Fetch-Site"] = fetchSite;
        if (origin is not null) http.Request.Headers.Origin = origin;
        if (forwardedHost is not null) http.Request.Headers["X-Forwarded-Host"] = forwardedHost;
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    private static int? StatusOf(AuthorizationFilterContext context)
    {
        new ValidateRequestOriginAntiForgeryAttribute().OnAuthorization(context);
        return (context.Result as ObjectResult)?.StatusCode;
    }

    [Theory]
    [InlineData("POST", "cross-site", "https://evil.example")]
    [InlineData("PUT", "cross-site", "https://evil.example")]
    [InlineData("PATCH", "cross-site", null)]
    [InlineData("DELETE", "same-site", "https://other.example.test")]
    [InlineData("POST", "something-new", null)]
    // The browser's word on the site is enough, whatever Origin says.
    [InlineData("POST", "cross-site", "https://hr.example.test")]
    // No Sec-Fetch-Site (plain HTTP, an old browser): Origin decides.
    [InlineData("POST", null, "https://evil.example")]
    [InlineData("POST", null, "http://hr.example.test.evil.example")]
    [InlineData("POST", null, "null")]
    [InlineData("POST", null, "not an address")]
    public void A_write_sent_from_another_site_is_refused(string method, string? fetchSite, string? origin) =>
        Assert.Equal(StatusCodes.Status403Forbidden, StatusOf(Context(method, fetchSite, origin)));

    [Theory]
    [InlineData("POST", "same-origin", "https://hr.example.test")]
    [InlineData("POST", "none", null)]
    [InlineData("POST", null, "https://hr.example.test")]
    [InlineData("POST", null, "http://HR.example.test:8443")]
    // A service or a script: no browser, so no session to misuse.
    [InlineData("POST", null, null)]
    // A read changes nothing.
    [InlineData("GET", "cross-site", "https://evil.example")]
    [InlineData("HEAD", "cross-site", null)]
    public void The_own_pages_a_service_and_a_read_pass(string method, string? fetchSite, string? origin) =>
        Assert.Null(StatusOf(Context(method, fetchSite, origin)));

    /// <summary>Behind the gateway a module's own host is the cluster's; the host the browser asked for is the forwarded one.</summary>
    [Fact]
    public void A_module_reads_the_host_the_gateway_forwarded()
    {
        Assert.Null(StatusOf(Context("POST", origin: "https://hr.example.test", forwardedHost: "hr.example.test:443", host: "hr-core-web:8080")));
        Assert.Null(StatusOf(Context("POST", origin: "https://hr.example.test", forwardedHost: "hr.example.test, proxy.local", host: "hr-core-web:8080")));
        Assert.Equal(StatusCodes.Status403Forbidden,
            StatusOf(Context("POST", origin: "https://evil.example", forwardedHost: "hr.example.test", host: "hr-core-web:8080")));
        Assert.Equal(StatusCodes.Status403Forbidden, StatusOf(Context("POST", origin: "https://evil.example", host: "hr-core-web:8080")));
    }

    [Fact]
    public void An_origin_the_deployment_opened_with_cors_passes_and_no_other()
    {
        Assert.Null(StatusOf(Context("POST", "cross-site", "https://portal.example.test", corsOrigin: "https://portal.example.test/")));
        Assert.Equal(StatusCodes.Status403Forbidden,
            StatusOf(Context("POST", "cross-site", "https://evil.example", corsOrigin: "https://portal.example.test")));
        Assert.Equal(StatusCodes.Status403Forbidden, StatusOf(Context("POST", "cross-site", corsOrigin: "https://portal.example.test")));
    }

    [Fact]
    public void The_rule_runs_after_the_authorization_policies() =>
        Assert.True(new ValidateRequestOriginAntiForgeryAttribute().Order > 0);

    [Theory]
    [InlineData("/a\r\nforged line")]
    [InlineData("/a\nforged line")]
    [InlineData("/a\u2028forged line")]
    [InlineData("/a\u0085forged line")]
    public void A_log_text_is_one_line(string text) => Assert.Equal("/a forged line", LogText.OneLine(text));

    [Fact]
    public void A_log_text_is_bounded_and_never_null()
    {
        Assert.Equal(LogText.MaxLength, LogText.OneLine(new string('x', 5000)).Length);
        Assert.Equal(string.Empty, LogText.OneLine(null));
    }

    [Fact]
    public void The_offers_log_names_a_code_never_the_message()
    {
        Assert.Equal("no-next-candidate", RecruitmentOfferService.NextDraftRefusalCode(RecruitmentOfferService.NoNextCandidateMessage));
        Assert.Equal("draft-failed", RecruitmentOfferService.NextDraftRefusalCode(RecruitmentOfferService.NextDraftFailedMessage));
        Assert.Equal("terms-or-eligibility", RecruitmentOfferService.NextDraftRefusalCode("الراتب خارج حدود الدرجة 1000 - 2000"));
    }
}
