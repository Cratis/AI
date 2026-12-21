// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;

namespace Cratis.AI.Providers.AvailableModels.for_AnthropicModelListing.when_listing;

/// <summary>
/// With nothing else to ask with, the failure names the refused token and what can be done instead.
/// </summary>
public class and_the_token_is_refused_without_a_usage_key : Specification
{
    readonly IModelCatalogReader _reader = Substitute.For<IModelCatalogReader>();
    Exception _result;

    void Establish() =>
        _reader.Read(Arg.Any<string>(), Arg.Any<IEnumerable<KeyValuePair<string, string>>>())
            .Returns<IEnumerable<ModelName>>(_ => throw new ModelCatalogUnavailable("https://api.anthropic.com/v1/models", 401));

    async Task Because() => _result = await Cratis.Specifications.Catch.Exception(async () =>
        await new AnthropicModelListing(_reader).List(new ConfiguredAIProvider(
            AIProviderId.New(),
            AIProviderType.Anthropic,
            "sk-ant-oat01-subscription")));

    [Fact] void should_report_that_the_catalog_cannot_be_read() => _result.ShouldBeOfExactType<ModelCatalogUnavailable>();
    [Fact] void should_say_the_token_was_refused() => _result.Message.ShouldContain("token was refused");
    [Fact] void should_say_the_models_can_be_named_by_hand() => _result.Message.ShouldContain("by hand");
}
