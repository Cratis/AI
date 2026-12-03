// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_sending_through_the_tenant_guard : Specification
{
    const string TenantKey = OutboundHttpRegistration.TenantProviders;
    static readonly Uri _endpoint = new("https://models.invalid/v1");

    [Theory]
    [InlineData(null)]
    [InlineData("different-origin.invalid")]
    async Task should_refuse_invalid_approval_before_connecting(string? approvedHost)
    {
        var proof = new ConnectionProbe();
        var registrations = RegisterTenantHost();
        ProbeTransport(registrations, proof, request => ChangeApproval(request, approvedHost));
        await using var services = registrations.BuildServiceProvider();

        var failure = await Send(services);

        failure.ShouldBeOfExactType<HttpRequestException>();
        proof.Hits.ShouldEqual(0);
    }

    [Fact]
    async Task should_connect_with_matching_approval()
    {
        var proof = new ConnectionProbe();
        var registrations = RegisterTenantHost();
        ProbeTransport(registrations, proof);
        await using var services = registrations.BuildServiceProvider();

        await Send(services);

        proof.Hits.ShouldEqual(1);
    }

    [Fact]
    void should_not_expose_an_origin_preflight_for_tenant_providers()
    {
        using var services = RegisterTenantHost().BuildServiceProvider();

        services.GetKeyedService<Func<Uri, bool>>(TenantKey).ShouldBeNull();
    }

    static ServiceCollection RegisterTenantHost()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:TenantEndpoints:Enabled"] = "true"
        }).Build();
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, AIProviderApiKey.NotSet) { Endpoint = _endpoint.AbsoluteUri };
        var tenant = Substitute.For<ITenantIdAccessor>();
        tenant.Current.Returns((TenantId)"org-a");
        var readModels = Substitute.For<IReadModels>();
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)provider.Id).Returns(provider);
        var registrations = new ServiceCollection();
        registrations.AddSingleton(provider).AddSingleton(tenant).AddScoped(_ => readModels);
        new GuardedEgressRegistration(configuration).Apply(registrations);
        return registrations;
    }

    static void ProbeTransport(IServiceCollection registrations, ConnectionProbe probe, Action<HttpRequestMessage>? beforeGuard = null)
    {
        var transport = registrations.Single(descriptor =>
            Equals(descriptor.ServiceKey, TenantKey) && descriptor.ServiceType == typeof(HttpMessageHandler));
        registrations.Replace(ServiceDescriptor.KeyedSingleton<HttpMessageHandler>(TenantKey, (services, key) =>
        {
            var guard = (DelegatingHandler)transport.KeyedImplementationFactory!(services, key);
            ((SocketsHttpHandler)guard.InnerHandler!).ConnectCallback = probe.Connect;

            // Negative cases tamper with approval between the real tenant handler and Guard.
            return beforeGuard is null ? guard : new ApprovalProbe(beforeGuard) { InnerHandler = guard };
        }));
    }

    static async Task<Exception?> Send(ServiceProvider services)
    {
        var provider = services.GetRequiredService<ConfiguredAIProvider>();
        var egress = services.GetRequiredService<ProviderEgress>();
        using var client = egress.CreateClient(provider, _endpoint, slot: null, hasCredential: false);
        return await Catch.Exception(async () =>
        {
            using var response = await client.GetAsync(_endpoint, TestContext.Current.CancellationToken);
        });
    }

    static void ChangeApproval(HttpRequestMessage request, string? approvedHost)
    {
        var key = OutboundHttpRegistration.ApprovedOrigin;
        if (approvedHost is null)
        {
            ((IDictionary<string, object?>)request.Options).Remove(key.Key);
        }
        else
        {
            request.Options.Set(key, new("https", approvedHost, 443));
        }
    }

    sealed class ApprovalProbe(Action<HttpRequestMessage> beforeGuard) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            beforeGuard(request);
            return base.SendAsync(request, cancellationToken);
        }
    }

    sealed class ConnectionProbe
    {
        int _hits;

        internal int Hits => _hits;

        internal ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _hits);
            throw new HttpRequestException("End of fake connection");
        }
    }
}
