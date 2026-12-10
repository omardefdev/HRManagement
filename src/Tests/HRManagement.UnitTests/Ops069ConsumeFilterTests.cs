using System.Diagnostics.Metrics;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-69 (P-8, D-69-3): <see cref="TenantIdConsumeFilter{T}"/> — a message bound to an agency runs inside the agency of its
/// <c>X-Tenant-ID</c> header; without the header (or with an empty or unreadable one) it is refused with the reason
/// <c>missing-tenant-header</c> (to <c>_error</c>: the exception is not one the retry policy repeats) and counted, and its consumer
/// never runs; a national or platform message without the header runs inside the national tenant on purpose.
/// </summary>
public class Ops069ConsumeFilterTests
{
    public interface IAgencyBoundProbe;

    private static Mock<ConsumeContext<T>> Context<T>(string? header) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.Setup(c => c.Headers).Returns(new StubHeaders(header));
        return context;
    }

    private static (Mock<IPipe<ConsumeContext<T>>> Pipe, Func<Guid?> Observed, Func<int> Calls) Pipe<T>() where T : class
    {
        Guid? observed = null;
        var calls = 0;
        var pipe = new Mock<IPipe<ConsumeContext<T>>>();
        pipe.Setup(p => p.Send(It.IsAny<ConsumeContext<T>>())).Returns<ConsumeContext<T>>(_ =>
        {
            calls++;
            observed = TenantIdFlow.Get();
            return Task.CompletedTask;
        });
        return (pipe, () => observed, () => calls);
    }

    [Fact]
    public async Task An_agency_bound_message_runs_inside_the_agency_of_its_header()
    {
        var agency = Guid.Parse("a0000001-0000-4000-8000-000000000001");
        var (pipe, observed, calls) = Pipe<IAgencyBoundProbe>();

        await new TenantIdConsumeFilter<IAgencyBoundProbe>().Send(Context<IAgencyBoundProbe>(agency.ToString("D")).Object, pipe.Object);

        Assert.Equal(1, calls());
        Assert.Equal(agency, observed());
        Assert.Null(TenantIdFlow.Get());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("not-a-guid")]
    public async Task An_agency_bound_message_without_its_agency_is_refused_by_name_counted_and_never_consumed(string? header)
    {
        var counted = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == ConsumerTenantBinding.CounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag.Key == "message")
                    counted.Add((string)tag.Value!);
        });
        listener.Start();

        var (pipe, _, calls) = Pipe<IAgencyBoundProbe>();
        var refused = await Assert.ThrowsAsync<MissingTenantHeaderException>(() =>
            new TenantIdConsumeFilter<IAgencyBoundProbe>().Send(Context<IAgencyBoundProbe>(header).Object, pipe.Object));

        Assert.Equal("missing-tenant-header", refused.Reason);
        Assert.StartsWith("missing-tenant-header:", refused.Message, StringComparison.Ordinal);
        Assert.Equal(nameof(IAgencyBoundProbe), refused.MessageType);
        Assert.Equal(0, calls());
        Assert.Contains(nameof(IAgencyBoundProbe), counted);
        // Not retried: the retry policy ignores a non-transient InvalidOperationException.
        Assert.IsAssignableFrom<InvalidOperationException>(refused);
        Assert.False(HRManagement.ServiceDefaults.Messaging.MessagingFaults.IsTransient(refused));
    }

    [Fact]
    public async Task A_platform_message_without_the_header_runs_inside_the_national_tenant_on_purpose()
    {
        var (pipe, observed, calls) = Pipe<IAgencyOnboarded>();

        await new TenantIdConsumeFilter<IAgencyOnboarded>().Send(Context<IAgencyOnboarded>(null).Object, pipe.Object);

        Assert.Equal(1, calls());
        Assert.Equal(NationalTenant.Id, observed());
        Assert.True(ConsumerTenantBinding.IsPlatformMessage(typeof(IPolicyPublished)));
        Assert.True(ConsumerTenantBinding.IsPlatformMessage(typeof(IReferenceDataChanged)));
        Assert.False(ConsumerTenantBinding.IsPlatformMessage(typeof(IEmployeeCreated)));
    }

    private sealed class StubHeaders(string? tenantHeader) : Headers
    {
        public IEnumerable<KeyValuePair<string, object>> GetAll()
        {
            if (tenantHeader is not null)
                yield return new KeyValuePair<string, object>(TenantIdMiddleware.HeaderName, tenantHeader);
        }

        public bool TryGetHeader(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out object? value)
        {
            if (key == TenantIdMiddleware.HeaderName && tenantHeader is not null)
            {
                value = tenantHeader;
                return true;
            }

            value = null;
            return false;
        }

        public T? Get<T>(string key, T? defaultValue = null) where T : class
        {
            if (key == TenantIdMiddleware.HeaderName && tenantHeader is T typed)
                return typed;
            return defaultValue;
        }

        public T? Get<T>(string key, T? defaultValue = null) where T : struct => defaultValue;

        public IEnumerator<HeaderValue> GetEnumerator() =>
            GetAll().Select(kv => new HeaderValue(kv.Key, kv.Value)).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
