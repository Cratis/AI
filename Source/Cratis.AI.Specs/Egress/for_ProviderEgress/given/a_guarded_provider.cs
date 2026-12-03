// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using Cratis.AI.Configuration;
using Cratis.AI.Conversations;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress.given;

public class a_guarded_provider : Specification
{
    protected const string Namespace = "org-a";
    protected const string Origin = "https://models.invalid";
    protected static readonly Uri Target = new($"{Origin}/v1/chat/completions");

    protected ConfiguredAIProvider Provider { get; } = new(AIProviderId.New(), AIProviderType.OpenAICompatible, "fixture-key") { Endpoint = $"{Origin}/v1" };
    protected ITenantIdAccessor Tenant { get; } = Substitute.For<ITenantIdAccessor>();
    protected IReadModels ReadModels { get; } = Substitute.For<IReadModels>();
    protected int TenantHits { get; private set; }
    protected int HostHits { get; private set; }
    protected Uri? SeenUri { get; private set; }
    protected bool SawApproval { get; private set; }

    protected static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    protected async Task<ChatResponse> Complete(Func<HttpResponseMessage> respond)
    {
        await using var services = Services(respond: _ => respond());
        using var client = (await services.GetRequiredService<IProviderChatClientFactory>().Create(Provider, "fixture"))!;
        return await client.GetResponseAsync([new(ChatRole.User, "hello")], cancellationToken: TestContext.Current.CancellationToken);
    }

    protected async Task<Exception?> Send(ServiceProvider services, bool hasCredential = true, string? slot = "correct", Action? beforeSend = null)
    {
        var egress = services.GetRequiredService<ProviderEgress>();
        var binding = slot switch
        {
            "correct" => egress.SlotFor(Provider, CredentialPurpose.Completion),
            "other-provider" => egress.SlotFor(Provider with { Id = AIProviderId.New() }, CredentialPurpose.Completion),
            null => null,
            _ => throw new ArgumentException("Unknown test slot", nameof(slot))
        };

        return await Catch.Exception(async () =>
        {
            using var http = egress.CreateClient(Provider, Target, binding, hasCredential);
            beforeSend?.Invoke();
            using var response = await http.GetAsync(Target, TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
        });
    }

    protected ServiceProvider Services(
        bool? enabled = true,
        bool bind = false,
        bool allowedByHost = false,
        bool registerTenant = true,
        Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
    {
        var values = new Dictionary<string, string?> { ["Cratis:AI:Egress:RequireCredentialBinding"] = bind.ToString() };
        if (enabled is not null)
        {
            values["Cratis:AI:Egress:TenantEndpoints:Enabled"] = enabled.Value.ToString();
        }

        if (allowedByHost)
        {
            values["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = Origin;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var registrations = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
            .AddSingleton(Substitute.For<IClaudeCodeStreamingProcess>()).AddScoped(_ => ReadModels);
        registrations.AddHttpClient(string.Empty).ConfigurePrimaryHttpMessageHandler(() => new VendorStub(_ => throw new InvalidOperationException("Unexpected unguarded send.")));
        if (registerTenant)
        {
            registrations.AddSingleton(Tenant);
        }

        registrations.AddCratisAI(ai => ai.WithGuardedEgress(configuration));
        registrations.AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Providers, (_, _) => new VendorStub(request =>
        {
            HostHits++;
            return respond?.Invoke(request) ?? new(HttpStatusCode.OK);
        }));
        if (enabled == true)
        {
            registrations.AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.TenantProviders, (_, _) => new VendorStub(request =>
            {
                TenantHits++;
                SeenUri = request.RequestUri;
                SawApproval = request.Options.TryGetValue(OutboundHttpRegistration.ApprovedOrigin, out var approved) &&
                    OutboundOrigins.TryParse(SeenUri, out var actual) && actual == approved;
                return respond?.Invoke(request) ?? new(HttpStatusCode.OK);
            }));
        }

        return registrations.BuildServiceProvider();
    }

    protected void Store(ConfiguredAIProvider provider) => ReadModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)Provider.Id).Returns(provider);

    void Establish() => Tenant.Current.Returns((TenantId)Namespace);

    sealed class VendorStub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
