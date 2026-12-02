// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Codex;
using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Providers.Refreshing.for_RecordRefreshedOpenAISubscription;

public class when_replaying_credential_revisions : Specification
{
    [Fact]
    async Task should_invalidate_the_credential_on_disconnect()
    {
        var id = AIProviderId.New();
        var key = new OpenAISubscriptionCredential("synthetic", "refresh", 84, "account").ToApiKey();
        var scenario = new ReadModelScenario<ConfiguredAIProvider>();
        await scenario.Given.ForEventSource(id).Events(
            new OpenAICodexProviderAdded("Codex", AIProviderApiKey.NotSet, MaxConcurrentJobs.NotSet),
            new OpenAISubscriptionCredentialRefreshed(key),
            new AIProviderCredentialBound("OpenAICodex|Subscription|https://chatgpt.com:443"));
        scenario.Instance!.ApiKey.ShouldEqual(key);

        await scenario.Given.ForEventSource(id).Events(new OpenAICodexProviderDisconnected(AIProviderApiKey.NotSet));

        scenario.Instance!.ApiKey.ShouldEqual(AIProviderApiKey.NotSet);
        scenario.Instance.CanUseCredential.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    async Task should_only_use_proof_for_the_latest_revision(bool earlierProof, bool latestProof)
    {
        var id = AIProviderId.New();
        var first = new OpenAISubscriptionCredential("first", "refresh-one", 42, "account").ToApiKey();
        var second = new OpenAISubscriptionCredential("second", "refresh-two", 84, "account").ToApiKey();
        var current = new ConfiguredAIProvider(id, AIProviderType.OpenAICodex, AIProviderApiKey.NotSet);
        var scenario = new ReadModelScenario<ConfiguredAIProvider>();
        await scenario.Given.ForEventSource(id).Events(new OpenAICodexProviderAdded("Codex", AIProviderApiKey.NotSet, MaxConcurrentJobs.NotSet));
        if (earlierProof)
        {
            await scenario.Given.ForEventSource(id).Events(await Bind(first));
            scenario.Instance!.ApiKey.ShouldEqual(first);
        }

        var latest = latestProof ? await Bind(second) : [new OpenAISubscriptionCredentialRefreshed(second)];
        await scenario.Given.ForEventSource(id).Events(latest);
        scenario.Instance!.ApiKey.ShouldEqual(latestProof ? second : AIProviderApiKey.NotSet);

        async Task<object[]> Bind(AIProviderApiKey key)
        {
            var result = await new RecordRefreshedOpenAISubscription(id, key)
                .Handle(BoundCredentialFixtures.Store(current), BoundCredentialFixtures.Policy());
            result.TryGetResult(out var events).ShouldBeTrue();
            return events!.Events.Select(entry => entry.Event).ToArray();
        }
    }
}
