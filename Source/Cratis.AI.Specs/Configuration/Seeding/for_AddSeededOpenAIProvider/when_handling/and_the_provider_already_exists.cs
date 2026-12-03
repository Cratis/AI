// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Configuration.Seeding.for_AddSeededOpenAIProvider.when_handling;

public class and_the_provider_already_exists : Specification
{
    static readonly AIProviderId _providerId = AIProviderId.New();

    Result<EventsWithConcurrencyScopes, Cratis.Arc.Validation.ValidationResult> _result;

    async Task Because()
    {
        var existing = new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, "synthetic-stored-key");
        using var scope = StartupSeedingScope.Begin();
        _result = await new AddSeededOpenAIProvider(_providerId, "OpenAI", "synthetic-seed-key")
            .Handle(BoundCredentialFixtures.Store(existing), BoundCredentialFixtures.Policy());
    }

    [Fact] void should_succeed() => _result.IsSuccess.ShouldBeTrue();

    [Fact]
    void should_append_nothing()
    {
        _result.TryGetResult(out var events);
        events.Events.ShouldBeEmpty();
    }
}
