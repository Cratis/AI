// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.AvailableModels.for_OpenAICompatibleModelListing.when_listing;

public class and_the_credential_has_no_binding : Specification
{
    [Fact]
    async Task should_allow_an_intentionally_keyless_provider()
    {
        var command = new Adding.AddOpenAICompatibleProvider("Gateway", "https://gateway.test", AIProviderApiKey.NotSet, MaxConcurrentJobs.NotSet);
        var result = command.Handle(BoundCredentialFixtures.Policy());
        result.TryGetResult(out var response).ShouldBeTrue();
        var scenario = new ReadModelScenario<ConfiguredAIProvider>();
        await scenario.Given.ForEventSource(response.Item1).Events(response.Item2.Events.Select(entry => entry.Event).ToArray());
        var reader = Substitute.For<IModelCatalogReader>();

        await new OpenAICompatibleModelListing(reader).List(scenario.Instance!);

        await reader.Received(1).Read("https://gateway.test/v1/models", Arg.Is<IEnumerable<KeyValuePair<string, string>>>(headers => !headers.Any()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("synthetic-key")]
    async Task should_refuse_without_asking_the_gateway(string key)
    {
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, key) { Endpoint = "https://gateway.test" };
        var reader = Substitute.For<IModelCatalogReader>();
        var error = await Catch.Exception(() => new OpenAICompatibleModelListing(reader).List(provider));

        error.ShouldBeOfExactType<ModelCatalogUnavailable>();
        reader.ReceivedCalls().ShouldBeEmpty();
    }
}
