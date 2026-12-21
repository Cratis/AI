// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens.given;

public class a_token_endpoint : Specification
{
    protected readonly List<HttpRequestMessage> _requests = [];
    protected readonly List<string> _bodies = [];
    protected HttpResponseMessage _answer = new(HttpStatusCode.NotFound);
    protected ClaudeSubscriptionTokens _tokens = null!;

    void Establish()
    {
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Handler(this)));
        _tokens = new(http, Substitute.For<ILogger<ClaudeSubscriptionTokens>>());
    }

    protected static HttpResponseMessage Answer(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };

    sealed class Handler(a_token_endpoint context) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            context._requests.Add(request);
            context._bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return context._answer;
        }
    }
}
