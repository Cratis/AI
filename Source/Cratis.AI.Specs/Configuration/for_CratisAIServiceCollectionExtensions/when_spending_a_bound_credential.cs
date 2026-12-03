// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.Seeding;
using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Adding;
using Cratis.AI.Providers.OpenAI;
using Cratis.AI.Providers.UsageReporting;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_spending_a_bound_credential
{
    const string Policy = "Cratis:AI:Egress:";
    const string Binding = Policy + "CredentialBindings:0:";

    [Theory]
    [InlineData("Usage", true)]
    [InlineData("Completion", false)]
    public async Task should_send_the_usage_credential_only_with_a_usage_binding(string purpose, bool allowed)
    {
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.OpenAI, "fixture-completion") { UsageApiKey = "fixture-usage" };
        var origin = new Uri("https://api.openai.com");
        var configuration = Configuration(provider, origin, purpose, "ApiKey");
        var hits = 0;
        var registrations = Services(configuration);
        registrations.AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Providers, (_, _) => new VendorStub(request =>
        {
            request.RequestUri!.Host.ShouldEqual(origin.Host);
            request.Headers.Authorization!.Parameter.ShouldEqual("fixture-usage");
            hits++;
            return "{\"data\":[]}";
        }));
        await using var services = registrations.BuildServiceProvider();
        var reporter = services.GetRequiredService<OpenAIUsageReporting>();

        if (allowed)
        {
            _ = await reporter.ReportFor(provider);
        }
        else
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => reporter.ReportFor(provider));
        }

        hits.ShouldEqual(allowed ? 2 : 0);
    }

    [Theory]
    [InlineData("Exchange", true)]
    [InlineData("Completion", false)]
    public async Task should_use_the_stored_provider_type_for_subscription_refresh(string purpose, bool allowed)
    {
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.OpenAICodex, AIProviderApiKey.NotSet);
        var origin = new Uri("https://auth.openai.com");
        var configuration = Configuration(provider, origin, purpose, "Subscription");
        var readModels = Substitute.For<IReadModels>();
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)provider.Id).Returns(provider);
        var hits = 0;
        var registrations = Services(configuration).AddScoped(_ => readModels);
        registrations.AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Providers, (_, _) => new VendorStub(request =>
        {
            request.Method.ShouldEqual(HttpMethod.Post);
            request.RequestUri.ShouldEqual(new Uri(origin, "/oauth/token"));
            hits++;
            return "{\"access_token\":\"fixture-access\",\"refresh_token\":\"fixture-rotated\",\"expires_in\":300}";
        }));
        await using var services = registrations.BuildServiceProvider();
        var exchanges = (OpenAISubscriptionTokens)services.GetRequiredService<IOpenAISubscriptionTokens>();
        var credential = new OpenAISubscriptionCredential("fixture-access", "fixture-refresh", 0, null);

        var result = await exchanges.RefreshFor(provider.Id, credential, TestContext.Current.CancellationToken);

        (result?.Refresh).ShouldEqual(allowed ? "fixture-rotated" : null);
        hits.ShouldEqual(allowed ? 1 : 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_spend_a_seeded_key_only_when_its_stable_provider_id_is_bound(bool approved)
    {
        var seed = new AddSeededOpenAIProvider(AIProviderId.New(), "Fixture", "fixture-seeded");
        using var scope = StartupSeedingScope.Begin();
        seed.Handle(null).TryGetResult(out var events).ShouldBeTrue();
        var added = Assert.IsType<OpenAIProviderAdded>(events.Single());
        var provider = new ConfiguredAIProvider(seed.Id, AIProviderType.OpenAI, added.ApiKey);
        var boundProvider = approved ? provider : provider with { Id = AIProviderId.New() };
        var origin = new Uri("https://api.openai.com");
        var configuration = Configuration(boundProvider, origin, "Completion", "ApiKey");
        var hits = 0;
        var registrations = Services(configuration);
        registrations.AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Providers, (_, _) => new VendorStub(request =>
        {
            request.RequestUri.ShouldEqual(new Uri(origin, "/v1/chat/completions"));
            request.Headers.Authorization!.Parameter.ShouldEqual("fixture-seeded");
            hits++;
            return "{\"choices\":[{\"message\":{\"content\":\"fixture\"}}]}";
        }));
        await using var services = registrations.BuildServiceProvider();
        var client = services.GetRequiredService<OpenAIProviderClient>();

        var result = await client.Complete("fixture", provider, "fixture-model", Effort.High, TestContext.Current.CancellationToken);

        result.Succeeded.ShouldEqual(approved);
        hits.ShouldEqual(approved ? 1 : 0);
    }

    static IConfiguration Configuration(ConfiguredAIProvider provider, Uri origin, string purpose, string kind) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Policy + "AllowedOrigins:0:Origin"] = origin.GetLeftPart(UriPartial.Authority),
            [Policy + "RequireCredentialBinding"] = "true",
            [Binding + "Namespace"] = "fixture-tenant",
            [Binding + "ProviderId"] = provider.Id.Value.ToString("D"),
            [Binding + "Purpose"] = purpose,
            [Binding + "ProviderType"] = provider.Type.ToString(),
            [Binding + "CredentialKind"] = kind,
            [Binding + "Origin"] = origin.GetLeftPart(UriPartial.Authority)
        }).Build();

    static IServiceCollection Services(IConfiguration configuration)
    {
        var tenant = Substitute.For<ITenantIdAccessor>();
        tenant.Current.Returns((TenantId)"fixture-tenant");
        var registrations = new ServiceCollection().AddLogging().AddSingleton(tenant).AddSingleton(TimeProvider.System);
        registrations.AddHttpClient(string.Empty).ConfigurePrimaryHttpMessageHandler(() => new VendorStub(_ => throw new InvalidOperationException("Unexpected unguarded send.")));
        return registrations.AddCratisAI(ai => ai.WithGuardedEgress(configuration));
    }

    sealed class VendorStub(Func<HttpRequestMessage, string> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(respond(request))
        });
    }
}
