// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Decisions.Configuring;

namespace Cratis.AI.Decisions.for_ConfiguredDecisionEngineResolver.when_resolving;

public class and_the_jev_credential_has_no_binding : given.a_resolver
{
    DecisionEngineConnection? _result;

    void Establish() => Configured(new ConfiguredDecisionEngine(DecisionEngineId.Default, DecisionEngineType.Jev)
    {
        ApiKey = "synthetic-key",
        Endpoint = "https://decision.test"
    });

    async Task Because() => _result = await _resolver.Resolve();

    [Fact] void should_not_return_a_connection() => _result.ShouldBeNull();
}
