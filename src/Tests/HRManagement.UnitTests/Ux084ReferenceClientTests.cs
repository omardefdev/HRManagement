using System.Net;
using HRManagement.ServiceDefaults.Integration;

namespace HRManagement.UnitTests;

/// <summary>PLAN-84 (P-5, P-12): HR.Core's reference client answers in it, not in it, or could not ask — and escapes what it puts in the path.</summary>
public sealed class Ux084ReferenceClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = new Uri("http://hr-core-web:8080/") };
    }

    private static (HrCoreReferenceClient Client, StubHandler Handler) Client(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var handler = new StubHandler(answer);
        return (new HrCoreReferenceClient(new Factory(handler)), handler);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, ReferenceCodeAnswer.InReference)]
    [InlineData(HttpStatusCode.NotFound, ReferenceCodeAnswer.NotInReference)]
    [InlineData(HttpStatusCode.Forbidden, ReferenceCodeAnswer.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, ReferenceCodeAnswer.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, ReferenceCodeAnswer.Unavailable)]
    public async Task A_status_maps_to_one_of_the_three_answers(HttpStatusCode status, ReferenceCodeAnswer expected)
    {
        var (client, handler) = Client(_ => new HttpResponseMessage(status));

        Assert.Equal(expected, await client.CheckAsync("Grade", "G5"));
        Assert.Equal("/api/lookup/reference-data/Grade/G5", Assert.Single(handler.Requests).AbsolutePath);
    }

    [Fact]
    public async Task A_question_about_a_day_names_it()
    {
        // PLAN-85 (P-5): Payroll asks for a grade that is in force, not only active.
        var (client, handler) = Client(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Equal(ReferenceCodeAnswer.NotInReference, await client.CheckAsync("Grade", "G5", new DateOnly(2026, 3, 1)));

        Assert.Equal("/api/lookup/reference-data/Grade/G5?asOf=2026-03-01", Assert.Single(handler.Requests).PathAndQuery);
    }

    [Fact]
    public async Task A_network_failure_or_a_timeout_is_could_not_ask()
    {
        var (failing, _) = Client(_ => throw new HttpRequestException("down"));
        var (slow, _) = Client(_ => throw new TaskCanceledException("timeout"));

        Assert.Equal(ReferenceCodeAnswer.Unavailable, await failing.CheckAsync("Grade", "G5"));
        Assert.Equal(ReferenceCodeAnswer.Unavailable, await slow.CheckAsync("Grade", "G5"));
    }

    [Fact]
    public async Task An_open_breaker_or_a_refused_token_is_could_not_ask_and_the_callers_own_cancellation_propagates()
    {
        // The resilience pipeline throws its own exceptions (an open breaker, a rejected timeout); the token provider an InvalidOperationException.
        var (breaker, _) = Client(_ => throw new Polly.CircuitBreaker.BrokenCircuitException("open"));
        var (token, _) = Client(_ => throw new InvalidOperationException("token endpoint answered 401"));
        var (cancelled, _) = Client(_ => throw new TaskCanceledException("caller"));

        Assert.Equal(ReferenceCodeAnswer.Unavailable, await breaker.CheckAsync("Grade", "G5"));
        Assert.Equal(ReferenceCodeAnswer.Unavailable, await token.CheckAsync("Grade", "G5"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.CheckAsync("Grade", "G5", cts.Token));
    }

    [Fact]
    public async Task A_code_with_a_slash_or_a_space_stays_one_escaped_segment_of_the_path()
    {
        var (client, handler) = Client(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Equal(ReferenceCodeAnswer.NotInReference, await client.CheckAsync("Grade", "G1/../x y"));

        var path = Assert.Single(handler.Requests).AbsoluteUri;
        Assert.Equal("http://hr-core-web:8080/api/lookup/reference-data/Grade/G1%2F..%2Fx%20y", path);
        Assert.Equal("api/lookup/reference-data/Grade/G1%2F..%2Fx%20y", HrCoreReferenceClient.PathFor("Grade", "G1/../x y"));
    }

    [Fact]
    public async Task A_host_with_no_configuration_cannot_ask()
    {
        Assert.Equal(ReferenceCodeAnswer.Unavailable, await new UnavailableHrCoreReferenceClient().CheckAsync("Grade", "G5"));
    }
}
