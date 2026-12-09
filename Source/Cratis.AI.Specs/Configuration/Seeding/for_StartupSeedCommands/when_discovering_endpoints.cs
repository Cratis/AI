// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Adding;
using Cratis.Arc;
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands.ModelBound;
using Cratis.Arc.Http;
using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.Seeding.for_StartupSeedCommands;

public class when_discovering_endpoints : Specification
{
    static readonly Type[] _seedTypes = [typeof(AddSeededOpenAIProvider), typeof(SeedAIProviderTierModels), typeof(SeedAgent)];

    readonly RecordingEndpointMapper _mapper = new();

    void Because()
    {
        var types = Substitute.For<ITypes>();
        types.All.Returns(typeof(AIManagementPolicy).Assembly.GetTypes());
        List<ICommandHandlerProvider> modelBoundProviders = [new CommandHandlerProvider(types)];
        var providers = Substitute.For<IInstancesOf<ICommandHandlerProvider>>();
        providers.GetEnumerator().Returns(_ => modelBoundProviders.GetEnumerator());
        using var services = new ServiceCollection()
            .Configure<ArcOptions>(_ => { })
            .AddSingleton<ICommandHandlerProviders>(new CommandHandlerProviders(providers))
            .BuildServiceProvider();

        _mapper.MapCommandEndpoints(services);
    }

    [Fact] void should_not_map_seed_execution_or_validation_endpoints() =>
        _mapper.Endpoints.Where(endpoint => _seedTypes.Any(type => endpoint.Name.Contains(type.FullName!, StringComparison.Ordinal))).ShouldBeEmpty();

    [Fact] void should_still_map_management_commands() =>
        _mapper.EndpointExists($"Execute{typeof(AddOpenAIProvider).FullName}").ShouldBeTrue();

    [Fact] void should_not_discover_seed_types_as_arc_commands() =>
        _seedTypes.Where(type => type.IsCommand()).ShouldBeEmpty();

    [Fact] void should_keep_the_management_policy_on_every_seed_type() =>
        _seedTypes.Where(type => type.GetCustomAttribute<AuthorizeAttribute>()?.Policy != AIManagementPolicy.Name).ShouldBeEmpty();

    sealed class RecordingEndpointMapper : IEndpointMapper
    {
        public List<(string Pattern, string Name)> Endpoints { get; } = [];

        public void MapGet(string pattern, Func<IHttpRequestContext, Task> handler, EndpointMetadata? metadata = null) => Record(pattern, metadata);

        public void MapPost(string pattern, Func<IHttpRequestContext, Task> handler, EndpointMetadata? metadata = null) => Record(pattern, metadata);

        public bool EndpointExists(string name) => Endpoints.Exists(endpoint => endpoint.Name == name);

        void Record(string pattern, EndpointMetadata? metadata) => Endpoints.Add((pattern, metadata?.Name ?? string.Empty));
    }
}
