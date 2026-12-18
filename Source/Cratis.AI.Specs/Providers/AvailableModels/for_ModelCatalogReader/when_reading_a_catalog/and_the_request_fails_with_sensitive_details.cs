// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader.when_reading_a_catalog;

public class and_the_request_fails_with_sensitive_details : given.a_reader_with_a_stubbed_endpoint
{
    const string Marker = "catalog-private-marker";

    void Establish() =>
        _failure = new HttpRequestException(Marker, new InvalidOperationException(Marker), HttpStatusCode.Forbidden);

    async Task Because()
    {
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, AIProviderApiKey.NotSet)
        {
            Endpoint = $"https://catalog.example/{Marker}"
        };
        await Cratis.Specifications.Catch.Exception(() => new OpenAICompatibleModelListing(_reader).List(provider));
    }

    [Fact] void should_not_log_sensitive_details_or_the_exception() => _logger.Entries.Single().ShouldNotContain(Marker);
    [Fact] void should_log_the_provider_display_name() => _logger.Entries.Single().ShouldContain("OpenAI-compatible gateway");
    [Fact] void should_log_the_failure_kind() => _logger.Entries.Single().ShouldContain(nameof(HttpRequestException));
    [Fact] void should_log_the_http_status() => _logger.Entries.Single().ShouldContain("403");
}
