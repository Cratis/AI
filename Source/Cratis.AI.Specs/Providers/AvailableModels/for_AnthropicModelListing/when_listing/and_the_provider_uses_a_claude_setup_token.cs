// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;

namespace Cratis.AI.Providers.AvailableModels.for_AnthropicModelListing.when_listing;

/// <summary>
/// A Claude OAuth token reads the model list when it is sent as a bearer token with the OAuth beta
/// header, so the provider's own credential is the first thing to ask with.
/// </summary>
public class and_the_provider_uses_a_claude_setup_token : Specification
{
    readonly IModelCatalogReader _reader = Substitute.For<IModelCatalogReader>();
    IEnumerable<KeyValuePair<string, string>> _headers;
    IEnumerable<ModelName> _result;

    void Establish() =>
        _reader.Read(Arg.Any<string>(), Arg.Do<IEnumerable<KeyValuePair<string, string>>>(headers => _headers = headers))
            .Returns([new ModelName("claude-sonnet-4-5")]);

    async Task Because() => _result = await new AnthropicModelListing(_reader).List(new ConfiguredAIProvider(
        AIProviderId.New(),
        AIProviderType.Anthropic,
        "sk-ant-oat01-subscription"));

    [Fact] void should_answer_with_what_anthropic_listed() => _result.ShouldContainOnly(new ModelName("claude-sonnet-4-5"));

    [Fact]
    void should_ask_as_a_bearer_of_the_token() =>
        _headers.ShouldContain(new KeyValuePair<string, string>("Authorization", "Bearer sk-ant-oat01-subscription"));

    [Fact] void should_ask_with_the_oauth_beta() => _headers.ShouldContain(new KeyValuePair<string, string>("anthropic-beta", "oauth-2025-04-20"));
}
