// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader.when_reading_a_catalog;

public class and_the_request_fails_with_sensitive_details : given.a_reader_with_a_stubbed_endpoint
{
    const string Marker = "catalog-private-marker";

    readonly List<(string Message, Exception? Exception)> _warnings = [];
    (string Message, Exception? Exception) _warning;

    void Establish()
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        _logger.WhenForAnyArgs(logger => logger.Log<Arg.AnyType>(default, default, default!, null, default!))
            .Do(call =>
            {
                if (call.ArgAt<LogLevel>(0) == LogLevel.Warning)
                {
                    // Generated loggers can clear the state as soon as Log returns.
                    var exception = call.ArgAt<Exception?>(3);
                    var formatter = call.ArgAt<Delegate>(4);
                    _warnings.Add(((string)formatter.DynamicInvoke(call[2], exception)!, exception));
                }
            });
        _failure = new HttpRequestException(Marker, new InvalidOperationException(Marker), HttpStatusCode.Forbidden);
    }

    async Task Because()
    {
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, AIProviderApiKey.NotSet)
        {
            Endpoint = $"https://catalog.example/{Marker}"
        };
        await Cratis.Specifications.Catch.Exception(() => new OpenAICompatibleModelListing(_reader).List(provider));
        _warning = _warnings.Single();
    }

    [Fact] void should_not_log_sensitive_details() => _warning.Message.ShouldNotContain(Marker);
    [Fact] void should_not_log_the_exception_object() => _warning.Exception.ShouldBeNull();
    [Fact] void should_log_the_provider_display_name() => _warning.Message.ShouldContain("OpenAI-compatible gateway");
    [Fact] void should_log_the_failure_kind() => _warning.Message.ShouldContain(nameof(HttpRequestException));
    [Fact] void should_log_the_http_status() => _warning.Message.ShouldContain("403");
}
