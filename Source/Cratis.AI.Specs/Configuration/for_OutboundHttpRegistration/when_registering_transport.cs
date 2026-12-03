// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using System.Text;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Cratis.AI.Egress;
using Cratis.AI.ReverseProxy;
using Cratis.AI.ReverseProxy.Discovery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_registering_transport : an_outbound_host
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task should_use_one_guard_even_without_configuration(bool ai, bool discovery, bool discoveryFirst)
    {
        var ordinary = Substitute.For<IHttpClientFactory>();
        var services = new ServiceCollection().AddSingleton(ordinary);
        if (discovery && discoveryFirst)
        {
            services.AddCratisAIModelDiscovery();
        }

        if (ai)
        {
            services.AddCratisAI(_ => { });
        }

        if (discovery && !discoveryFirst)
        {
            services.AddCratisAIModelDiscovery();
        }

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        provider.GetKeyedServices<Func<HttpClient>>(OutboundHttpRegistration.Name).Count().ShouldEqual(1);
        if (ai)
        {
            using var client = OutboundHttpRegistration.CreateClient(provider);
            var failure = await Catch.Exception(() => client.GetAsync("http://127.0.0.1:1"));
            failure.ShouldBeOfExactType<HttpRequestException>();
        }

        if (discovery)
        {
            var result = await provider.GetRequiredService<ModelDiscovery>().Probe("http://127.0.0.1:1", string.Empty, CancellationToken.None);
            result.Reachable.ShouldBeFalse();
        }

        ordinary.ReceivedCalls().Count().ShouldEqual(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_validate_tls_without_network_fetches(bool streaming)
    {
        using var provider = new ServiceCollection().AddCratisAI(_ => { }).BuildServiceProvider();
        using var handler = streaming
            ? provider.GetRequiredKeyedService<Func<TimeSpan, TimeSpan, HttpMessageHandler>>(OutboundHttpRegistration.Name)(
                TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1))
            : provider.GetRequiredKeyedService<HttpMessageHandler>(OutboundHttpRegistration.Name);
        var options = ((SocketsHttpHandler)((DelegatingHandler)handler).InnerHandler!).SslOptions;

        options.CertificateChainPolicy!.DisableCertificateDownloads.ShouldBeTrue();
        options.CertificateChainPolicy.RevocationMode.ShouldEqual(X509RevocationMode.NoCheck);
        options.CertificateChainPolicy.TrustMode.ShouldEqual(X509ChainTrustMode.System);
        options.RemoteCertificateValidationCallback.ShouldBeNull();
    }

    [Fact]
    public void should_require_the_guarded_registration_instead_of_falling_back_to_the_ordinary_factory()
    {
        var ordinary = Substitute.For<IHttpClientFactory>();
        using var provider = new ServiceCollection().AddSingleton(ordinary).BuildServiceProvider();
        Catch.Exception(() => OutboundHttpRegistration.CreateClient(provider)).ShouldBeOfExactType<InvalidOperationException>();
        ordinary.ReceivedCalls().Count().ShouldEqual(0);
    }

    [Theory]
    [InlineData("http://models.invalid", null)]
    [InlineData("https://*.invalid", null)]
    [InlineData("https://models.invalid/?", null)]
    [InlineData("https://models.invalid/#", null)]
    [InlineData("https://user@models.invalid", null)]
    [InlineData("https://models.invalid/a/..", null)]
    [InlineData("https://models.invalid:/", null)]
    [InlineData("https://models.invalid", "0.0.0.0/0")]
    [InlineData("https://models.invalid", "10.0.0.0/8")]
    [InlineData("https://models.invalid", "169.254.169.254")]
    [InlineData("https://models.invalid", "fe80::1")]
    [InlineData("https://models.invalid", "10.0.0.1/24")]
    public async Task should_reject_an_invalid_policy_at_startup(string origin, string? pin)
    {
        var builder = CreateHostBuilder(ConfigurationFor(origin, pin is null ? [] : [pin]));
        builder.Services.AddCratisAIModelDiscovery();
        using var host = builder.Build();
        var failure = await Catch.Exception(() => host.StartAsync(TestContext.Current.CancellationToken));
        failure.ShouldBeOfExactType<InvalidOperationException>();
    }

    [Fact]
    public async Task should_start_and_deny_traffic_with_an_explicit_empty_list()
    {
        await using var json = new MemoryStream(Encoding.UTF8.GetBytes("""{"Cratis":{"AI":{"Egress":{"AllowedOrigins":[]}}}}"""));
        var builder = CreateHostBuilder(new ConfigurationBuilder().AddJsonStream(json).Build());
        builder.Services.AddCratisAI(_ => { });
        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        using var client = OutboundHttpRegistration.CreateClient(host.Services);
        var failure = await Catch.Exception(() => client.GetAsync("http://127.0.0.1:1"));
        failure.ShouldBeOfExactType<HttpRequestException>();
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task should_reject_conflicting_entries_for_the_same_canonical_origin()
    {
        var entries = PolicyEntries("https://bücher.invalid", "127.0.0.1");
        entries["Cratis:AI:Egress:AllowedOrigins:1:Origin"] = "HTTPS://xn--bcher-kva.invalid:443/";
        var builder = CreateHostBuilder(new ConfigurationBuilder().AddInMemoryCollection(entries).Build());
        builder.Services.AddCratisAI(_ => { }).AddCratisAIModelDiscovery();
        using var host = builder.Build();
        var failure = await Catch.Exception(() => host.StartAsync(TestContext.Current.CancellationToken));
        failure.ShouldBeOfExactType<InvalidOperationException>();
        Catch.Exception(() => host.Services.GetRequiredService<ModelDiscovery>()).ShouldBeOfExactType<InvalidOperationException>();
    }

    [Fact]
    public async Task should_keep_the_startup_policy_after_configuration_reloads()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var builder = CreateHostBuilder(config);
        builder.Services.AddCratisAI(_ => { });
        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        foreach (var (key, value) in PolicyEntries("http://127.0.0.1:1", "127.0.0.1"))
        {
            config[key] = value;
        }

        config.Reload();
        host.Services.GetRequiredService<OutboundOptions>().IsAllowed(new Uri("http://127.0.0.1:1")).ShouldBeFalse();
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    static HostApplicationBuilder CreateHostBuilder(IConfiguration configuration)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddConfiguration(configuration);
        return builder;
    }
}
