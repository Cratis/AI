// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Decisions.Jev.for_JevDecisionEngineClient.when_deciding;

public class and_rounding_accumulates_across_choices : given.a_jev_client
{
    static readonly DecisionChoiceId[] _choices = ["a", "b", "c", "d", "e", "f"];

    DecisionEngineAnswers _result;

    void Establish() => JevAnswers(
        """
        { "answers": { "q0": { "probabilities": { "a": 0.1667, "b": 0.1667, "c": 0.1667, "d": 0.1667, "e": 0.1667, "f": 0.1667 } } } }
        """);

    async Task Because() => _result = await _client.Decide([new(DecisionContext.FromText("Example"), _choices)], _connection);

    [Fact]
    void should_return_the_rounded_distribution_unchanged() =>
        _result.Distributions[0].ShouldEqual<DecisionOutcome>(_choices.Select(choice => new DecisionOutcome(choice, 0.1667)));
}
