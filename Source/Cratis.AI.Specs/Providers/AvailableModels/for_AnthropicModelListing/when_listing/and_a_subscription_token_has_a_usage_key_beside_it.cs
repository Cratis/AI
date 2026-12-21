// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;

namespace Cratis.AI.Providers.AvailableModels.for_AnthropicModelListing.when_listing;

/// <summary>
/// When Anthropic refuses the subscription token for the model list, the usage reporting key
/// configured beside it is an ordinary organization key as far as Anthropic is concerned. Asking
/// with it is worth a try before telling somebody to type model names by hand.
/// </summary>
public class and_a_subscription_token_has_a_usage_key_beside_it : Specification
{
    readonly IModelCatalogReader _reader = Substitute.For<IModelCatalogReader>();
    readonly List<List<KeyValuePair<string, string>>> _asked = [];
    IEnumerable<ModelName> _result;

    void Establish() =>
        _reader.Read(Arg.Any<string>(), Arg.Any<IEnumerable<KeyValuePair<string, string>>>())
            .Returns(call =>
            {
                var headers = call.Arg<IEnumerable<KeyValuePair<string, string>>>().ToList();
                _asked.Add(headers);
                return headers.Exists(header => header.Key == "Authorization")
                    ? throw new ModelCatalogUnavailable("https://api.anthropic.com/v1/models", 401)
                    : Task.FromResult<IEnumerable<ModelName>>([new ModelName("claude-sonnet-4-5")]);
            });

    async Task Because() => _result = await new AnthropicModelListing(_reader).List(new ConfiguredAIProvider(
        AIProviderId.New(),
        AIProviderType.Anthropic,
        "sk-ant-oat01-subscription")
    {
        UsageApiKey = "sk-ant-admin01-organization",
    });

    [Fact] void should_answer_with_what_anthropic_listed() => _result.ShouldContainOnly(new ModelName("claude-sonnet-4-5"));
    [Fact] void should_ask_with_the_token_first() => _asked[0].Exists(header => header.Value.Contains("oat01")).ShouldBeTrue();

    [Fact]
    void should_ask_with_the_usage_key_next() =>
        _asked[1].ShouldContain(new KeyValuePair<string, string>("x-api-key", "sk-ant-admin01-organization"));
}
