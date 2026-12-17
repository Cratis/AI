// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader.given;

public class a_reader_with_a_stubbed_endpoint : Specification
{
    protected ModelCatalogReader _reader;
    protected HttpStatusCode _statusCode;
    protected string _body;
    protected HttpRequestMessage _request;
    protected ILogger<ModelCatalogReader> _logger;
    protected Exception? _failure;

    void Establish()
    {
        _statusCode = HttpStatusCode.OK;
        _body = "{}";

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new StubHandler(this)));
        _logger = Substitute.For<ILogger<ModelCatalogReader>>();
        _reader = new(factory, _logger);
    }

    sealed class StubHandler(a_reader_with_a_stubbed_endpoint context) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            context._request = request;
            if (context._failure is { } failure)
            {
                return Task.FromException<HttpResponseMessage>(failure);
            }

            return Task.FromResult(new HttpResponseMessage(context._statusCode)
            {
                Content = new StringContent(context._body, Encoding.UTF8, "application/json")
            });
        }
    }
}
