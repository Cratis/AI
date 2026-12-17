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

    [Fact] void should_name_the_origin() => _result.Message.ShouldContain("https://models.example.test:8443");
    [Fact] void should_not_name_the_user_information() => _result.Message.ShouldNotContain("someone");
    [Fact] void should_not_name_the_path_or_query() => _result.Message.ShouldNotContain("hidden");
}
