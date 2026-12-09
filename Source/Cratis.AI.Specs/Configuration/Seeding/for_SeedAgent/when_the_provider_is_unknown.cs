// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Configuration.Seeding.given;
using Cratis.AI.Providers;

namespace Cratis.AI.Configuration.Seeding.for_SeedAgent;

public class when_the_provider_is_unknown : a_startup_seed_pipeline<SeedAgent>
{
    CommandResult _result;

    async Task Because() => _result = await Execute(
        new SeedAgent("Greeting", "Greeter", "Answers the greeting.", ModelTier.Fast, AIProviderId.New()),
        StartupPipeline);

    [Fact] void should_not_succeed() => _result.ShouldNotBeSuccessful();
    [Fact] void should_identify_the_unknown_provider() => _result.ShouldHaveValidationErrorFor("The selected provider is unknown");
    [Fact] void should_append_nothing() => _scenario.AppendedEvents.ShouldBeEmpty();
}
