// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader.when_reading_a_catalog;

public class and_the_address_carries_user_information_and_a_query : given.a_reader_with_a_stubbed_endpoint
{
    Exception _result;

    void Establish() => _statusCode = HttpStatusCode.Unauthorized;

    async Task Because() =>
        _result = await Cratis.Specifications.Catch.Exception(() => _reader.Read("https://someone:hidden@models.example.test:8443/v1/models?tenant=hidden", []));

    [Fact] void should_name_only_the_origin_in_the_error() => _result.Message.ShouldEqual("Model discovery at https://models.example.test:8443 returned HTTP 401.");
    [Fact] void should_name_only_the_origin_in_the_log() => _logger.Entries.Single().ShouldContain("at https://models.example.test:8443 answered with 401");
    [Fact] void should_not_log_the_user_information_path_or_query() => _logger.Entries.Single().ShouldNotContain("hidden");
}
