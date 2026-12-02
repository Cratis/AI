// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Adding;

namespace Cratis.AI.Providers.Reconfiguring.for_ReconfigureOpenAICompatibleProvider;

public class when_targeting_a_different_provider_type : Specification
{
    ManagementCommandScenario<ReconfigureOpenAICompatibleProvider> _scenario;
    readonly AIProviderId _provider = AIProviderId.New();
    CommandResult _result;

    void Establish()
    {
        _scenario = new();
        _scenario.Given.ForEventSource(_provider).Events(new OpenAIProviderAdded("OpenAI", "synthetic-key", MaxConcurrentJobs.NotSet));
    }

    async Task Because() => _result = await _scenario.Execute(new ReconfigureOpenAICompatibleProvider(_provider, "https://gateway.test", "replacement"));

    [Fact] void should_append_nothing() => _scenario.AppendedEvents.ShouldBeEmpty();
    [Fact] void should_refuse_the_change() => _result.IsSuccess.ShouldBeFalse();
}
