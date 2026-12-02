// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Adding;

namespace Cratis.AI.Providers.UsageReporting.SettingCredential.for_SetAIProviderUsageCredential;

public class when_replacing_a_bound_usage_credential : Specification
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_only_use_the_replacement_with_its_own_binding(bool bindReplacement)
    {
        var id = AIProviderId.New();
        var scenario = new ReadModelScenario<ConfiguredAIProvider>();
        await scenario.Given.ForEventSource(id).Events(
            new AnthropicProviderAdded("Anthropic", "completion", MaxConcurrentJobs.NotSet),
            new AIProviderCredentialBound("Anthropic|ApiKey|https://api.anthropic.com:443"));
        await scenario.Given.ForEventSource(id).Events(await Bind("first-usage"));
        scenario.Instance!.UsageApiKey.Value.ShouldEqual("first-usage");

        var replacement = bindReplacement
            ? await Bind("second-usage")
            : [new AIProviderUsageCredentialSet("second-usage")];
        await scenario.Given.ForEventSource(id).Events(replacement);

        scenario.Instance!.ApiKey.Value.ShouldEqual("completion");
        scenario.Instance.UsageApiKey.Value.ShouldEqual(bindReplacement ? "second-usage" : string.Empty);

        async Task<object[]> Bind(AIProviderApiKey key)
        {
            var result = await new SetAIProviderUsageCredential(id, key)
                .Handle(BoundCredentialFixtures.Store(scenario.Instance), BoundCredentialFixtures.Policy());
            result.TryGetResult(out var batch).ShouldBeTrue();
            return batch.Events.Select(entry => entry.Event).ToArray();
        }
    }
}
