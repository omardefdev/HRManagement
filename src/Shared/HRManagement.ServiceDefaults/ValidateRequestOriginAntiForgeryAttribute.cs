using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// Cross-site request forgery protection of an API controller's writes: a POST, PUT, PATCH or DELETE that a browser sent from another
/// site is refused with 403. An API is reached with a gateway session as well as with a bearer token, and the module cannot tell them
/// apart (the gateway turns the session into a bearer token), so the rule reads what the browser itself says about the request and a
/// page cannot change: <c>Sec-Fetch-Site</c>, and <c>Origin</c> for a browser or an address (plain HTTP) without it. A caller that
/// sends neither is no browser: a service or a script, which holds no session to misuse. Pages keep their form token
/// (<see cref="AutoValidateAntiforgeryUnlessApiFilter"/>), and an API action may ask for the token as well.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ValidateRequestOriginAntiForgeryAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    public const string RefusalCode = "cross_site_request";
    public const string RefusalMessage = "رُفض الطلب: أُرسل من موقع آخر.";

    /// <summary>As the framework's own token filter: after the authorization policies.</summary>
    public int Order => 1000;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.HttpContext.Request;
        if (!RequestOrigin.IsWrite(request.Method) || !RequestOrigin.IsFromAnotherSite(request))
            return;

        // The origins the deployment opened with CORS are its own front ends.
        var allowed = context.HttpContext.RequestServices.GetService<IConfiguration>()?.GetSection("Cors:AllowedOrigins").Get<string[]>();
        if (RequestOrigin.IsListed(request, allowed))
            return;

        context.Result = new ObjectResult(new { error = RefusalMessage, code = RefusalCode }) { StatusCode = StatusCodes.Status403Forbidden };
    }
}

/// <summary>What a browser says about where a request comes from.</summary>
public static class RequestOrigin
{
    private const string FetchSiteHeader = "Sec-Fetch-Site";
    private const string ForwardedHostHeader = "X-Forwarded-Host";

    public static bool IsWrite(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);

    public static bool IsFromAnotherSite(HttpRequest request)
    {
        // "none": the user's own act (an address typed, a bookmark). Anything unknown counts as another site.
        var site = request.Headers[FetchSiteHeader].ToString();
        if (site.Length > 0)
            return !site.Equals("same-origin", StringComparison.OrdinalIgnoreCase) && !site.Equals("none", StringComparison.OrdinalIgnoreCase);

        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
            return false;

        // "null" (a sandboxed frame, a file) is no address. The port is left out: a proxy may drop it from Host, and cookies ignore it.
        return !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
               || (!uri.Host.Equals(request.Host.Host, StringComparison.OrdinalIgnoreCase)
                   && !uri.Host.Equals(ForwardedHost(request), StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsListed(HttpRequest request, IReadOnlyCollection<string>? allowedOrigins)
    {
        var origin = request.Headers.Origin.ToString();
        return origin.Length > 0
               && allowedOrigins is not null
               && allowedOrigins.Any(a => origin.Equals(a.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The host the browser asked the gateway for. A page of another site cannot set the header without a CORS preflight.</summary>
    private static string ForwardedHost(HttpRequest request)
    {
        var value = request.Headers[ForwardedHostHeader].ToString();
        var comma = value.IndexOf(',', StringComparison.Ordinal);
        return new HostString((comma < 0 ? value : value[..comma]).Trim()).Host;
    }
}
