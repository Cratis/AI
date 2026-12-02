// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Decisions.Jev;
using Cratis.AI.Providers;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Decisions.Configuring.for_UseJevDecisionEngine;

public class when_binding_a_credential : Specification
{
    [Theory]
    [InlineData(false, false, "", true)]
    [InlineData(false, false, "https://other.test", false)]
    [InlineData(true, false, "", false)]
    [InlineData(true, true, "", true)]
    async Task should_reuse_only_the_bound_active_selection(bool choseBuiltIn, bool enterKey, string endpoint, bool accepted)
    {
        var source = (EventSourceId)DecisionEngineId.Default;
        var scenario = new ReadModelScenario<ConfiguredDecisionEngine>();
        await scenario.Given.ForEventSource(source).Events(
            new JevDecisionEngineSelected("original", JevDefaults.Model, JevDefaults.Endpoint),
            new JevCredentialBound(CredentialBinding.CanonicalOrigin(JevDefaults.Endpoint.Value)));
        if (choseBuiltIn)
        {
            await scenario.Given.ForEventSource(source).Events(new BuiltInDecisionEngineSelected());
        }

        var store = BoundCredentialFixtures.Store(null);
        store.ReadModels.GetInstanceById<ConfiguredDecisionEngine>(Arg.Any<ReadModelKey>()).Returns(scenario.Instance!);
        var result = await new UseJevDecisionEngine(enterKey ? "replacement" : "", "", endpoint)
            .Handle(store, BoundCredentialFixtures.Policy());

        result.IsSuccess.ShouldEqual(accepted);
        if (result.TryGetResult(out var batch))
        {
            batch.ConcurrencyScopes[source].SequenceNumber.ShouldEqual(new EventSequenceNumber(17));
            await scenario.Given.ForEventSource(source).Events(batch.Events.Select(entry => entry.Event).ToArray());
            scenario.Instance!.ApiKey.Value.ShouldEqual(enterKey ? "replacement" : "original");
            scenario.Instance.Endpoint.ShouldEqual(JevDefaults.Endpoint);
            scenario.Instance.Model.ShouldEqual(JevDefaults.Model);
        }
    }
}
