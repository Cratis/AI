// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader.when_reading_a_catalog;

public class and_the_request_fails_with_a_message_that_repeats_the_address : given.a_reader_with_a_stubbed_endpoint
{
    const string Address = "https://someone:hidden@models.example.test:8443/v1/models?tenant=hidden";
    Exception _result;

    void Establish() => _failure = new HttpRequestException(HttpRequestError.ConnectionError, $"Could not connect to {Address}");

    async Task Because() =>
        _result = await Cratis.Specifications.Catch.Exception(() => _reader.Read(Address, []));

    [Fact] void should_report_the_discovery_failure() => _result.ShouldBeOfExactType<ModelCatalogUnavailable>();
    [Fact] void should_name_the_origin_and_the_kind_of_failure() => _result.Message.ShouldEqual("https://models.example.test:8443 could not be asked for its models - the request failed (ConnectionError).");
    [Fact] void should_not_carry_the_failure_message_onward() => _result.ToString().ShouldNotContain("hidden");
    [Fact] void should_log_the_kind_of_failure() => _logger.Entries.Single().ShouldContain("(ConnectionError)");
    [Fact] void should_not_log_the_user_information_path_or_query() => _logger.Entries.Single().ShouldNotContain("hidden");
}
