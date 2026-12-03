// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using Cratis.AI.Conversations;
using Cratis.AI.Decisions;
using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.AvailableModels;
using Cratis.Arc.Tenancy;
using Cratis.DependencyInjection;
using Cratis.Types;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_using_guarded_egress : Specification
{
    const string Policy = "Cratis:AI:Egress:";

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task should_use_only_the_pins_for_each_engines_authority(bool guardFirst, bool pinEngine)
    {
        await using var engine = Listener();
        var hits = 0;
        engine.MapGet("/readyz", () =>
        {
            Interlocked.Increment(ref hits);
            return Results.Ok();
        });
        engine.MapGet("/v1/models", () =>
        {
            Interlocked.Increment(ref hits);
            return Results.Json(new { data = Array.Empty<object>() });
        });
        await engine.StartAsync(TestContext.Current.CancellationToken);
        var address = engine.Urls.Single();
        var authority = pinEngine ? "DecisionEngineOrigins" : "AllowedOrigins";
        var configuration = Configuration(new Dictionary<string, string?>
        {
            [$"{Policy}{authority}:0:Origin"] = address,
            [$"{Policy}{authority}:0:Destinations:0"] = "127.0.0.1"
        });
        var registrations = Services(configuration);
        registrations.AddCratisAI(ai =>
        {
            if (guardFirst)
            {
                ai.WithGuardedEgress(configuration).WithDecisions();
            }
            else
            {
                ai.WithDecisions().WithGuardedEgress(configuration);
            }
        });
        await using var services = registrations.AddBindingsByConvention().AddSelfBindings().BuildServiceProvider();
        var clients = new InstancesOf<IDecisionEngineClient>(Cratis.Types.Types.Instance, services).ToDictionary(client => client.Type);

        var builtIn = await clients[DecisionEngineType.BuiltIn].Probe(new(DecisionEngineType.BuiltIn, address, DecisionEngineApiKey.NotSet, "fixture"), TestContext.Current.CancellationToken);
        var jev = await clients[DecisionEngineType.Jev].Probe(new(DecisionEngineType.Jev, address, "fixture-key", "fixture"), TestContext.Current.CancellationToken);

        builtIn.IsReachable.ShouldEqual(pinEngine);
        jev.IsReachable.ShouldEqual(!pinEngine);
        hits.ShouldEqual(1);
        services.GetRequiredService<OutboundOriginPolicy>().IsAllowed(new Uri(address)).ShouldEqual(!pinEngine);
    }

    [Fact]
    public void should_keep_the_host_preflight_closed_for_tenant_only_origins()
    {
        var configuration = Configuration(new Dictionary<string, string?> { [Policy + "TenantEndpoints:Enabled"] = "true" });
        using var services = Services(configuration).AddCratisAI(ai => ai.WithGuardedEgress(configuration)).BuildServiceProvider();

        services.GetRequiredService<OutboundOriginPolicy>().IsAllowed(new Uri("https://tenant-models.invalid")).ShouldBeFalse();
    }

    [Fact]
    public void should_leave_unused_configuration_inert()
    {
        var configuration = Configuration(new Dictionary<string, string?> { [Policy + "AllowedOrigins:0:Origin"] = "invalid" });
        using var services = Services(configuration).AddCratisAI(_ => { }).BuildServiceProvider();

        services.GetService<OutboundOriginPolicy>().ShouldBeNull();
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, true, true, false, true)]
    [InlineData(true, true, false, true, true)]
    [InlineData(false, true, false, true, true)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, true, true, true, true)]
    [InlineData(false, true, false, true, false, AIProviderType.OpenAI)]
    public async Task should_only_launch_a_child_for_an_approved_origin_with_isolation_or_an_exemption(
        bool streaming, bool approvedOrigin, bool isolated, bool exempt, bool shouldStart, AIProviderType providerType = AIProviderType.Anthropic)
    {
        var settings = new Dictionary<string, string?>
        {
            [Policy + "AllowedOrigins:0:Origin"] = approvedOrigin ? "https://api.anthropic.com" : "https://example.invalid"
        };
        if (isolated)
        {
            settings[Policy + "AllowNetworkIsolatedSubprocesses"] = "true";
        }

        if (exempt)
        {
            settings[Policy + "UnguardedSubprocessProviders:0"] = "Anthropic";
        }

        var configuration = Configuration(settings);
        using var log = new ProviderWarnings();
        var streamingProcess = Substitute.For<IClaudeCodeStreamingProcess>();
        var completionProcess = Substitute.For<IClaudeCodeProcess>();
        completionProcess.Run(Arg.Any<ProcessStartInfo>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ClaudeCodeOutput(0, "{\"is_error\":false,\"subtype\":\"success\",\"result\":\"fixture\"}"));
        var registrations = Services(configuration).AddLogging(logging => logging.AddProvider(log)).AddSingleton(TimeProvider.System)
            .AddSingleton(streamingProcess).AddSingleton(completionProcess)
            .AddCratisAI(ai => ai.WithGuardedEgress(configuration));
        await using var services = registrations.BuildServiceProvider();
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), providerType, "sk-ant-oat01-fixture");
        var cancellation = TestContext.Current.CancellationToken;

        if (streaming)
        {
            using var client = await services.GetRequiredService<IProviderChatClientFactory>().Create(provider, "claude-fixture");
            var failure = await Catch.Exception(() => client!.GetResponseAsync([new ChatMessage(ChatRole.User, "fixture")], cancellationToken: cancellation));
            if (!shouldStart)
            {
                failure.ShouldBeOfExactType<HttpRequestException>();
            }
        }
        else
        {
            var result = await services.GetRequiredService<AnthropicProviderClient>().Complete("fixture", provider, "claude-fixture", Effort.High, cancellation);
            result.Succeeded.ShouldEqual(shouldStart);
        }

        var starts = streamingProcess.ReceivedCalls().Concat(completionProcess.ReceivedCalls())
            .Select(call => (ProcessStartInfo)call.GetArguments()[0]!).ToArray();
        starts.Length.ShouldEqual(shouldStart ? 1 : 0);
        log.Providers.ShouldEqual(shouldStart && exempt && !isolated ? [AIProviderType.Anthropic] : Array.Empty<AIProviderType>());
        if (shouldStart)
        {
            starts[0].Environment["ANTHROPIC_BASE_URL"].ShouldEqual("https://api.anthropic.com");
            starts[0].Environment.ContainsKey("HTTPS_PROXY").ShouldBeFalse();
        }
    }

    [Fact]
    public async Task should_warn_about_the_exemption_at_host_startup()
    {
        using var log = new ProviderWarnings();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Production
        });
        builder.Logging.ClearProviders().AddProvider(log);
        builder.Configuration[Policy + "UnguardedSubprocessProviders:0"] = "Anthropic";
        builder.Services.AddCratisAI(ai => ai.WithGuardedEgress(builder.Configuration));
        using var host = builder.Build();
        var cancellation = TestContext.Current.CancellationToken;

        await host.StartAsync(cancellation);

        log.Providers.ShouldEqual([AIProviderType.Anthropic]);
        await host.StopAsync(cancellation);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("OpenAI")]
    [InlineData("0")]
    public void should_reject_names_that_do_not_identify_a_supported_subprocess_provider(string name)
    {
        var configuration = Configuration(new Dictionary<string, string?> { [Policy + "UnguardedSubprocessProviders:0"] = name });

        var failure = Catch.Exception(() => Services(configuration).AddCratisAI(ai => ai.WithGuardedEgress(configuration)));

        failure.ShouldBeOfExactType<InvalidOperationException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_refuse_anthropic_http_requests_to_a_disallowed_origin_while_subprocesses_are_exempt(bool chat)
    {
        var configuration = Configuration(new Dictionary<string, string?> { [Policy + "UnguardedSubprocessProviders:0"] = "Anthropic" });
        var unguardedHttp = Substitute.For<IHttpClientFactory>();
        unguardedHttp.CreateClient(Arg.Any<string>()).Returns(_ => throw new InvalidOperationException("Unexpected unguarded HTTP transport."));
        await using var services = Services(configuration).AddSingleton(TimeProvider.System).AddSingleton(unguardedHttp)
            .AddSingleton(Substitute.For<IClaudeCodeStreamingProcess>()).AddSingleton(Substitute.For<IClaudeCodeProcess>())
            .AddCratisAI(ai => ai.WithGuardedEgress(configuration))
            .AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Providers,
                (_, _) => throw new InvalidOperationException("Unexpected HTTP transport for a disallowed origin."))
            .BuildServiceProvider();
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.Anthropic, "api-key-fixture");

        if (chat)
        {
            var factory = services.GetRequiredService<IProviderChatClientFactory>();
            (await Catch.Exception(async () =>
            {
                using var client = await factory.Create(provider, "claude-fixture");
            })).ShouldBeOfExactType<HttpRequestException>();
        }
        else
        {
            var result = await services.GetRequiredService<AnthropicProviderClient>()
                .Complete("fixture", provider, "claude-fixture", Effort.High, TestContext.Current.CancellationToken);
            result.Succeeded.ShouldBeFalse();
            result.IsTransient.ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(false, false, true, false, 1)]
    [InlineData(true, true, true, false, 1)]
    [InlineData(true, false, true, false, 0)]
    [InlineData(false, false, false, false, 1)]
    [InlineData(false, false, true, true, 1)]
    [InlineData(false, false, false, true, 1)]
    public async Task should_limit_sdk_requests_to_the_approved_handoff(bool bindingRequired, bool approved, bool redirect, bool streaming, int expectedRequests)
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var redirected = Listener();
        var redirectedRequests = 0;
        redirected.MapPost("/unexpected", () =>
        {
            Interlocked.Increment(ref redirectedRequests);
            return Results.Ok();
        });
        await redirected.StartAsync(cancellation);
        var redirectOrigin = redirected.Urls.Single();
        await using var backend = Listener();
        var initialRequests = 0;
        backend.MapPost("/v1/chat/completions", () =>
        {
            Interlocked.Increment(ref initialRequests);
            return redirect
                ? Results.Redirect(redirectOrigin + "/unexpected", preserveMethod: true)
                : Results.BadRequest(new { error = new { message = "fixture-sensitive-error" } });
        });
        await backend.StartAsync(cancellation);
        var origin = backend.Urls.Single();
        var id = Guid.NewGuid();
        var configuration = Configuration(new Dictionary<string, string?>
        {
            [Policy + "AllowedOrigins:0:Origin"] = origin,
            [Policy + "AllowedOrigins:0:Destinations:0"] = "127.0.0.1",
            [Policy + "AllowedOrigins:1:Origin"] = redirectOrigin,
            [Policy + "AllowedOrigins:1:Destinations:0"] = "127.0.0.1",
            [Policy + "RequireCredentialBinding"] = bindingRequired.ToString(),
            [Policy + "CredentialBindings:0:Namespace"] = "Fixture",
            [Policy + "CredentialBindings:0:ProviderId"] = id.ToString("D"),
            [Policy + "CredentialBindings:0:Purpose"] = "Completion",
            [Policy + "CredentialBindings:0:ProviderType"] = "OpenAICompatible",
            [Policy + "CredentialBindings:0:Origin"] = approved ? origin : redirectOrigin
        });
        var tenant = Substitute.For<ITenantIdAccessor>();
        tenant.Current.Returns(new TenantId("Fixture"));
        var registrations = Services(configuration)
            .AddSingleton(tenant)
            .AddSingleton(Substitute.For<IClaudeCodeStreamingProcess>())
            .AddCratisAI(ai => ai.WithGuardedEgress(configuration));
        await using var services = registrations.BuildServiceProvider();
        var factory = services.GetRequiredService<IProviderChatClientFactory>();
        var provider = new ConfiguredAIProvider(id, AIProviderType.OpenAICompatible, "fixture-key") { Endpoint = origin };

        var failure = await Catch.Exception(async () =>
        {
            using var client = await factory.Create(provider, "fixture");
            var messages = new[] { new ChatMessage(ChatRole.User, "fixture") };
            if (streaming)
            {
                await using var updates = client!.GetStreamingResponseAsync(messages, cancellationToken: cancellation).GetAsyncEnumerator(cancellation);
                _ = await updates.MoveNextAsync();
            }
            else
            {
                _ = await client!.GetResponseAsync(messages, cancellationToken: cancellation);
            }
        });

        failure.ShouldNotBeNull();
        failure!.ToString().Contains("fixture-sensitive-error", StringComparison.Ordinal).ShouldBeFalse();
        initialRequests.ShouldEqual(expectedRequests);
        redirectedRequests.ShouldEqual(0);
    }

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public async Task should_apply_model_listing_restrictions_only_when_guarded(bool guarded, bool approved, bool redirect, bool canList)
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var backend = Listener();
        var modelList = Results.Json(new { data = new[] { new { id = "fixture" } } });
        var hits = 0;
        var redirectHits = 0;
        backend.MapGet("/v1/models", () =>
        {
            Interlocked.Increment(ref hits);
            return redirect ? Results.Redirect("/catalog") : modelList;
        });
        backend.MapGet("/catalog", () =>
        {
            Interlocked.Increment(ref redirectHits);
            return modelList;
        });
        await backend.StartAsync(cancellation);
        var origin = backend.Urls.Single();
        var configuration = Configuration(approved
            ? new()
            {
                [Policy + "AllowedOrigins:0:Origin"] = origin,
                [Policy + "AllowedOrigins:0:Destinations:0"] = "127.0.0.1"
            }
            : new());
        var registrations = Services(configuration);
        registrations.AddCratisAI(ai =>
        {
            if (guarded)
            {
                ai.WithGuardedEgress(configuration);
            }
        });
        await using var services = registrations.AddBindingsByConvention().AddSelfBindings().BuildServiceProvider();
        var models = services.GetRequiredService<OpenAICompatibleModelListing>();
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.OpenAICompatible, AIProviderApiKey.NotSet) { Endpoint = origin };

        if (canList)
        {
            (await models.List(provider)).Single().Value.ShouldEqual("fixture");
        }
        else
        {
            (await Catch.Exception(() => models.List(provider))).ShouldBeOfExactType<ModelCatalogUnavailable>();
        }

        hits.ShouldEqual(!guarded || approved ? 1 : 0);
        redirectHits.ShouldEqual(!guarded && redirect ? 1 : 0);
    }

    static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    static IServiceCollection Services(IConfiguration configuration) => new ServiceCollection().AddLogging().AddSingleton(configuration).AddHttpClient();

    static WebApplication Listener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }

    sealed class ProviderWarnings : ILoggerProvider, ILogger
    {
        internal List<AIProviderType> Providers { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning && state is IEnumerable<KeyValuePair<string, object?>> fields &&
                fields.FirstOrDefault(field => field.Key == "ProviderType").Value is AIProviderType type)
            {
                Providers.Add(type);
            }
        }

        public void Dispose()
        {
        }
    }
}
