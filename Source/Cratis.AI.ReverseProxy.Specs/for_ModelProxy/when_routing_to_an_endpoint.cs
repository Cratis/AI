// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_routing_to_an_endpoint : given.an_in_memory_proxy
{
    [Theory]
    [InlineData("/ai/v1/chat/completions")]
    [InlineData("/ai/endpoints/unrouted/v1/chat/completions")]
    public async Task should_forward_the_selected_endpoint(string path)
    {
        BuildProxy();
        await using var body = new MemoryStream("""{"model":"llama3"}"""u8.ToArray());

        var response = await Send(HttpMethods.Post, path, body);

        response.Response.StatusCode.ShouldEqual(StatusCodes.Status200OK);
        await _transport.Received(1).Send(
            Arg.Is<Endpoints.ModelEndpoint>(endpoint => endpoint.Id == _endpoint.Id && endpoint.BaseUrl == _endpoint.BaseUrl),
            Arg.Is<HttpRequestMessage>(request => request.RequestUri.Host == "unrouted.models.proxy"),
            Arg.Any<CancellationToken>());
    }
}
