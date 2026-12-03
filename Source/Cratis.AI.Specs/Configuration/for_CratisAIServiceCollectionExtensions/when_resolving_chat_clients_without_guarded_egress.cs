// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Conversations;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.UsageReporting;
using Cratis.AI.Usage.Daily;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Chronicle;
using Cratis.Chronicle.Auditing;
using Cratis.Chronicle.ReadModels;
using Cratis.DependencyInjection;
using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_resolving_chat_clients_without_guarded_egress : Specification
{
    IServiceCollection _services;
    IProviderChatClientFactory _factoryWithoutConventions;
    IProviderChatClientFactory _factoryWithConventions;
    IAIChatClients _chatClients;

    void Establish() => _services = new ServiceCollection()
        .AddLogging()
        .AddOptions()
        .AddSingleton(TimeProvider.System)
        .AddSingleton<ICausationManager, CausationManager>()
        .AddSingleton(Substitute.For<IReadModels>())
        .AddSingleton(Substitute.For<IEventStore>())
        .AddSingleton(Substitute.For<IRecordedAgentSessions>())
        .AddSingleton(Substitute.For<IInstancesOf<ICanReportAIUsage>>())
        .AddSingleton(Substitute.For<IInstancesOf<ICanReportAIProviderCapacity>>())
        .AddSingleton(Substitute.For<ICommandPipeline>())
        .AddSingleton(Substitute.For<ISystemExecution>())
        .AddSingleton(Substitute.For<IHttpRequestContextAccessor>())
        .AddCratisAI(_ => { });

    void Because()
    {
        // Generated conventions can mask the missing default registration.
        using (var defaultProvider = _services.BuildServiceProvider(validateScopes: true))
        {
            _factoryWithoutConventions = defaultProvider.GetService<IProviderChatClientFactory>();
        }

        using var provider = _services.AddBindingsByConvention().BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        _factoryWithConventions = scope.ServiceProvider.GetRequiredService<IProviderChatClientFactory>();
        _chatClients = scope.ServiceProvider.GetRequiredService<IAIChatClients>();
    }

    [Fact] void should_resolve_the_default_factory_without_generated_conventions() => _factoryWithoutConventions.ShouldBeOfExactType<ProviderChatClientFactory>();
    [Fact] void should_resolve_the_default_factory_with_convention_bindings() => _factoryWithConventions.ShouldBeOfExactType<ProviderChatClientFactory>();
    [Fact] void should_resolve_chat_clients_with_convention_bindings() => _chatClients.ShouldBeOfExactType<AIChatClients>();
}
