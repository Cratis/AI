// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using Cratis.AI.ReverseProxy.Endpoints;
using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_a_model_request_is_read : given.an_in_memory_proxy
{
    string _forwarded;

    void Establish()
    {
        _transport.Send(Arg.Any<ModelEndpoint>(), Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                _forwarded = await call.Arg<HttpRequestMessage>().Content.ReadAsStringAsync();
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
        BuildProxy();
    }

    [Theory]
    [InlineData("""{"model":"llama3","model":"llama3"}""")]
    [InlineData("""{"MODEL":"llama3","model":"llama3"}""")]
    [InlineData("""{"model":"llama3","m\u006fdel":"llama3"}""")]
    [InlineData("""{"model":"llama3""")]
    public async Task should_refuse_a_body_without_one_unambiguous_model(string json)
    {
        await using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var response = await Send(HttpMethods.Post, "/ai/v1/chat/completions", body);

        response.Response.StatusCode.ShouldEqual(StatusCodes.Status400BadRequest);
        await _transport.DidNotReceiveWithAnyArgs().Send(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task should_forward_the_original_body_when_the_root_model_is_unambiguous()
    {
        const string json = """ { "options": { "model": "other" }, "m\u006fdel": "llama3" } """;
        await using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var response = await Send(HttpMethods.Post, "/ai/v1/chat/completions", body);

        response.Response.StatusCode.ShouldEqual(StatusCodes.Status200OK);
        _forwarded.ShouldEqual(json);
    }
}
