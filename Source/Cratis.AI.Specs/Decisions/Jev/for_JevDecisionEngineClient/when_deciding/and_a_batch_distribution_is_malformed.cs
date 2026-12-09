// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Decisions.Jev.for_JevDecisionEngineClient.when_deciding;

public class and_a_batch_distribution_is_malformed : given.a_jev_client
{
    [Theory]
    [InlineData("\"yes\": 1", typeof(DecisionChoicesNotCovered))]
    [InlineData("\"yes\": 0.5, \"no\": 0.5, \"extra\": 0", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": \"NaN\", \"no\": 1", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": 1e999, \"no\": 0", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": -0.00001, \"no\": 1", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": 1.00001, \"no\": 0", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": 0.4, \"no\": 0.4", typeof(DecisionEngineRefusedTheRequest))]
    [InlineData("\"yes\": 0.2, \"no\": 0.5, \"ye\\u0073\": 0.5", typeof(DecisionEngineRefusedTheRequest))]
    async Task should_refuse_a_malformed_batch(string probabilities, Type failureType)
    {
        var failure = await Catch.Exception(() => Decide(probabilities));

        (failure?.GetType()).ShouldEqual(failureType);
    }

    [Fact]
    async Task should_return_rounded_probabilities_unchanged_in_caller_order()
    {
        var result = await Decide("\"no\": 0.66665, \"yes\": 0.33333");

        result.Distributions[1].ShouldEqual<DecisionOutcome>([new DecisionOutcome("yes", 0.33333), new DecisionOutcome("no", 0.66665)]);
    }

    Task<DecisionEngineAnswers> Decide(string probabilities)
    {
        JevAnswers($$"""{ "answers": { "q0": { "probabilities": { "one": 1 } }, "q1": { "probabilities": { {{probabilities}} } } } }""");
        var context = DecisionContext.FromText("Example");
        return _client.Decide([new(context, ["one"]), new(context, ["yes", "no"])], _connection);
    }
}
