// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Arc.Validation;
using Cratis.Execution;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.Seeding.for_AISeeder;

public class when_running_startup_seeds : Specification
{
    readonly List<object> _appended = [];
    readonly List<CommandResult> _outside = [];
    bool _first;
    bool _second;
    int _outsideWrites;

    async Task Because()
    {
        var agent = new SeededAgent("Greeting", "Greeter", "Answers.", ModelTier.Fast);
        var seed = new SeededOpenAIProvider("OpenAI", "synthetic-seed", [agent], TierModels.NotSet);
        var id = seed.ProviderId;
        var pipeline = Substitute.For<ICommandPipeline>();
        var exists = false;
        var policy = BoundCredentialFixtures.Policy();
        pipeline.Execute(Arg.Any<object>()).Returns(async call =>
        {
            if (call[0] is AddSeededOpenAIProvider provider)
            {
                var store = BoundCredentialFixtures.Store(exists ? new(id, AIProviderType.OpenAI, AIProviderApiKey.NotSet) : null);
                var result = await provider.Handle(store, policy);
                return Record(result.Match<Result<IEnumerable<object>, ValidationResult>>(
                    events => Result<IEnumerable<object>, ValidationResult>.Success(events.Events.Select(entry => entry.Event)),
                    error => error));
            }

            return Record(call[0] switch
            {
                SeedAIProviderTierModels models => models.Handle(exists ? new(id, models.Models) : null),
                SeedAgent command => command.Handle(exists ? new(AgentId.For(agent.Purpose), agent.Name) : null),
                _ => throw new InvalidOperationException()
            });
        });

        var requests = new HttpRequestContextAccessor();
        var system = new SystemExecution(new CurrentPrincipalAccessor(requests));
        await using var services = new ServiceCollection()
            .AddSingleton(pipeline)
            .AddSingleton<IHttpRequestContextAccessor>(requests)
            .AddSingleton<ISystemExecution>(system)
            .AddLogging()
            .BuildServiceProvider();
        using var seeder = new AISeeder([seed], services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<AISeeder>.Instance);

        using (AIInternalExecution.Begin(system, requests))
        {
            _outside.Add(await pipeline.Execute(new AddSeededOpenAIProvider(id, seed.Name, seed.ApiKey)));
            _outside.Add(await pipeline.Execute(new SeedAIProviderTierModels(id, TierModels.NotSet)));
            _outside.Add(await pipeline.Execute(new SeedAgent(agent.Purpose, agent.Name, agent.Description, agent.Tier, id)));
        }

        _outsideWrites = _appended.Count;
        _first = await seeder.RunOnce();
        exists = true;
        _second = await seeder.RunOnce();
    }

    [Fact] void should_refuse_every_command_outside_seeding_even_with_system_authority() => _outside.TrueForAll(result => !result.IsSuccess).ShouldBeTrue();
    [Fact] void should_write_nothing_outside_seeding() => _outsideWrites.ShouldEqual(0);
    [Fact] void should_succeed_on_start_and_restart() => (_first && _second).ShouldBeTrue();
    [Fact] void should_write_the_provider_models_and_agent_only_once() => _appended.Count.ShouldEqual(6);

    CommandResult Record(Result<IEnumerable<object>, ValidationResult> result)
    {
        if (!result.TryGetResult(out var events))
        {
            return CommandResult.Error(CorrelationId.New(), "Refused");
        }

        _appended.AddRange(events);
        return CommandResult.Success(CorrelationId.New());
    }
}
