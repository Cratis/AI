// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Decisions.Jev.for_JevDecisionEngineClient.when_deciding;

public class and_a_batch_distribution_is_malformed : given.a_jev_client
{
    static readonly string[] _malformed =
    [
        "\"yes\": 0.5, \"no\": 0.5, \"extra\": 0",
        "\"yes\": -0.1, \"no\": 1.1",
        "\"yes\": 1e999, \"no\": 0",
        "\"yes\": 0.4, \"no\": 0.4",
        "\"yes\": 0.2, \"no\": 0.5, \"ye\\u0073\": 0.5"
    ];

    readonly List<Exception> _refused = [];
    Exception _missing;
    DecisionEngineAnswers _rounded;

    async Task Because()
    {
        foreach (var probabilities in _malformed)
        {
            _refused.Add(await Catch.Exception(() => Decide(probabilities)));
        }

        _missing = await Catch.Exception(() => Decide("\"yes\": 1"));
        _rounded = await Decide("\"no\": 0.66665, \"yes\": 0.33333");
    }

    [Fact] void should_refuse_each_malformed_batch() => _refused.ForEach(refused => refused.ShouldBeOfExactType<DecisionEngineRefusedTheRequest>());
    [Fact] void should_preserve_the_missing_choice_failure() => _missing.ShouldBeOfExactType<DecisionChoicesNotCovered>();

    [Fact]
    void should_return_rounded_probabilities_unchanged_in_caller_order() =>
        _rounded.Distributions[1].ShouldEqual<DecisionOutcome>([new DecisionOutcome("yes", 0.33333), new DecisionOutcome("no", 0.66665)]);

    Task<DecisionEngineAnswers> Decide(string probabilities)
    {
        JevAnswers($$"""{ "answers": { "q0": { "probabilities": { "one": 1 } }, "q1": { "probabilities": { {{probabilities}} } } } }""");
        var context = DecisionContext.FromText("Example");
        return _client.Decide([new(context, ["one"]), new(context, ["yes", "no"])], _connection);
    }
}
