// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Agents.Skills.Adding;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers;

namespace Cratis.AI.Configuration.Seeding.for_StartupSeedCommandHandlers;

public class when_looking_up_handlers : Specification
{
    readonly StartupSeedCommandHandlers _handlers = new();
    readonly (object Command, Type Dependency)[] _seeds =
    [
        (new AddSeededOpenAIProvider(AIProviderId.NotSet, AIProviderName.NotSet, AIProviderApiKey.NotSet), typeof(ConfiguredAIProvider)),
        (new SeedAIProviderTierModels(AIProviderId.NotSet, TierModels.NotSet), typeof(SeededTierModelsHistory)),
        (new SeedAgent(LanguageModelPurpose.NotSet, AgentName.NotSet, AgentDescription.NotSet, ModelTier.Fast, AIProviderId.NotSet), typeof(SeededAgentPresence))
    ];

    ICommandHandler?[] _resolved;
    bool _foundNonSeed;

    void Because()
    {
        _resolved = [.. _seeds.Select(seed => _handlers.TryGetHandlerFor(seed.Command, out var handler) ? handler : null)];
        _foundNonSeed = _handlers.TryGetHandlerFor(new AddAgentSkill(AgentId.NotSet, "A skill", "Some content."), out _);
    }

    [Fact] void should_resolve_a_handler_for_each_seed_type() =>
        _resolved.Select(handler => handler?.CommandType).ShouldEqual(_seeds.Select(seed => seed.Command.GetType()));

    [Fact] void should_use_each_seed_handlers_read_model_dependency() =>
        _resolved.SelectMany(handler => handler?.Dependencies ?? []).ShouldEqual(_seeds.Select(seed => seed.Dependency));

    [Fact] void should_not_resolve_a_non_seed_command() => _foundNonSeed.ShouldBeFalse();
}
