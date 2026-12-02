using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// DEMO-PAY: one person signed in to the demo server, as the server checks sign in (<see cref="AcOps36VpsBootTests.SignInAsync"/>: the
/// code flow through the edge, a cookie session; the password grant is closed there). Pages are read with the client that follows
/// redirects; a form is posted with the token its page renders, by a client of the same cookies that does not follow the answer; an
/// API client sends the antiforgery token its endpoint issues. Every act therefore carries its person and its audit. The gateway
/// limits each user's requests: a 429 is waited out as <c>Retry-After</c> says.
/// </summary>
internal sealed class DemoSession : IDisposable
{
    private static readonly Regex TokenAfterName =
        new(@"name=""__RequestVerificationToken""[^>]*value=""(?<v>[^""]+)""", RegexOptions.IgnoreCase);

    private static readonly Regex TokenBeforeName =
        new(@"value=""(?<v>[^""]+)""[^>]*name=""__RequestVerificationToken""", RegexOptions.IgnoreCase);

    private static readonly Regex Alert =
        new(@"<div[^>]*class=""[^""]*\balert\b[^""]*""[^>]*>(?<t>.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private readonly HttpClient _post;

    private DemoSession(string user, HttpClient follow, CookieContainer cookies)
    {
        User = user;
        Follow = follow;
        Cookies = cookies;
        // A bulk entry of a month for the whole agency writes thousands of days in one post: more than the client's 60 seconds.
        _post = AcOps36VpsBootTests.NewClient(cookies, followRedirects: false);
        _post.Timeout = TimeSpan.FromMinutes(10);
    }

    public string User { get; }

    /// <summary>The signed-in client that follows redirects (pages).</summary>
    public HttpClient Follow { get; }

    public CookieContainer Cookies { get; }

    public static async Task<DemoSession> SignInAsync(string user, string password, string startPath)
    {
        var (client, cookies) = await AcOps36VpsBootTests.SignInAsync(user, password, startPath);
        return new DemoSession(user, client, cookies);
    }

    public static string Url(string path) => $"https://{AcOps36VpsBootTests.AppDomain}{path}";

    /// <summary>
    /// An API client of this person on <paramref name="prefix"/> (<c>/ui/payroll/</c>, <c>/ui/hr-core/</c>, or <c>/</c> for the
    /// reviewer, who reaches payroll's review API there only), with the antiforgery token of <paramref name="tokenPath"/>.
    /// </summary>
    public async Task<PayrollApi> ApiAsync(EvidenceRecorder recorder, string prefix, string tokenPath, string tag)
    {
        var http = AcOps36VpsBootTests.NewClient(Cookies, followRedirects: false);
        http.Timeout = TimeSpan.FromMinutes(10);
        http.BaseAddress = new Uri(Url(prefix));
        using var issued = await http.GetAsync(tokenPath);
        var text = await issued.Content.ReadAsStringAsync();
        Assert.True(issued.IsSuccessStatusCode && text.TrimStart().StartsWith('{'),
            $"{User}: the antiforgery token of {prefix}{tokenPath} answered {(int)issued.StatusCode}.");
        using var token = JsonDocument.Parse(text);
        http.DefaultRequestHeaders.Add(token.RootElement.GetProperty("headerName").GetString()!, token.RootElement.GetProperty("requestToken").GetString());
        return new PayrollApi(http, recorder, User, tag);
    }

    /// <summary>A page, following its redirects: the final status, the final path and the body.</summary>
    public async Task<(int Status, string Path, string Body)> PageAsync(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var response = await Follow.GetAsync(Url(path));
            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 30)
            {
                await Task.Delay(Wait(response));
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            var final = response.RequestMessage!.RequestUri!;
            var where = string.Equals(final.Host, AcOps36VpsBootTests.AppDomain, StringComparison.OrdinalIgnoreCase) ? final.PathAndQuery : final.Host + final.AbsolutePath;
            return ((int)response.StatusCode, where, body);
        }
    }

    /// <summary>The antiforgery token the page renders in its form.</summary>
    public async Task<string> TokenOfAsync(string pagePath)
    {
        var (status, where, body) = await PageAsync(pagePath);
        var match = TokenAfterName.Match(body);
        if (!match.Success)
            match = TokenBeforeName.Match(body);
        Assert.True(status == 200 && match.Success, $"{User}: {pagePath} answered {status} at {where} with no form token.");
        return WebUtility.HtmlDecode(match.Groups["v"].Value);
    }

    /// <summary>Posts a form (its token among the fields) without following the answer: the status and the redirect's target.</summary>
    public async Task<(int Status, string? Location, string Body)> PostFormAsync(string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var list = fields.ToList();
        for (var attempt = 1; ; attempt++)
        {
            using var response = await _post.PostAsync(Url(path), new FormUrlEncodedContent(list));
            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 30)
            {
                await Task.Delay(Wait(response));
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            return ((int)response.StatusCode, response.Headers.Location?.OriginalString, body);
        }
    }

    /// <summary>The page a post redirected to, and the messages its alerts show (the flash of the post), decoded.</summary>
    public async Task<string> FlashAfterAsync(string? location)
    {
        if (string.IsNullOrEmpty(location))
            return "";
        var path = location.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new Uri(location).PathAndQuery : location;
        var (_, _, body) = await PageAsync(path);
        return Alerts(body);
    }

    /// <summary>The text of a page's alerts, decoded (Razor encodes Arabic), one line each.</summary>
    public static string Alerts(string html) =>
        string.Join(" | ", Alert.Matches(html)
            .Select(m => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(m.Groups["t"].Value, "<[^>]+>", " ")), @"\s+", " ").Trim())
            .Where(t => t.Length > 0));

    private static TimeSpan Wait(HttpResponseMessage response)
    {
        var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
        return wait < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : wait;
    }

    public void Dispose()
    {
        _post.Dispose();
        Follow.Dispose();
    }
}
