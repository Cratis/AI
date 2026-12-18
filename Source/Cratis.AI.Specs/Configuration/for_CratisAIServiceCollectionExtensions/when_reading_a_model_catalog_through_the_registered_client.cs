// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Providers.AvailableModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_reading_a_model_catalog_through_the_registered_client : Specification
{
    const string Address = "https://gateway.example.test/hidden-path-segment/v1/models";
    readonly CapturedLogs _logs = new();
    ServiceProvider _provider;

    void Establish()
    {
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace))
            .AddCratisAI(_ => { });
        services.AddHttpClient(ModelCatalogReader.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Unauthorized());
        _provider = services.BuildServiceProvider();
    }

    async Task Because()
    {
        var reader = new ModelCatalogReader(
            _provider.GetRequiredService<IHttpClientFactory>(),
            _provider.GetRequiredService<ILogger<ModelCatalogReader>>());
        await Cratis.Specifications.Catch.Exception(() => reader.Read(Address, []));
        await _provider.DisposeAsync();
    }

    [Fact] void should_log_the_failed_discovery() => _logs.Messages.ShouldNotBeEmpty();
    [Fact] void should_not_log_the_catalog_path() => _logs.Messages.Any(message => message.Contains("hidden-path-segment")).ShouldBeFalse();

    sealed class Unauthorized : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
    }

    sealed class CapturedLogs : ILoggerProvider, ILogger
    {
        readonly List<string> _messages = [];

        internal IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}
