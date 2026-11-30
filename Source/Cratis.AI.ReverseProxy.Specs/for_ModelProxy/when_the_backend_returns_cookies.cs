// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.Endpoints;
using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_the_backend_returns_cookies : given.an_in_memory_proxy
{
    bool _forwardedCallerCookie;
    HttpContext _response;

    void Establish()
    {
        _transport.Send(Arg.Any<ModelEndpoint>(), Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _forwardedCallerCookie = call.Arg<HttpRequestMessage>().Headers.Contains("Cookie");
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.TryAddWithoutValidation("Set-Cookie", ["first=1", "second=2"]);
            return response;
        });
        BuildProxy();
    }

    async Task Because() => _response = await Send(HttpMethods.Get, "/ai/endpoints/unrouted/v1/models", configure: request => request.Headers.Cookie = "caller=1");

    [Fact] void should_not_forward_the_caller_cookie() => _forwardedCallerCookie.ShouldBeFalse();
    [Fact] void should_not_expose_backend_cookies() => _response.Response.Headers.ContainsKey("Set-Cookie").ShouldBeFalse();
    [Fact] void should_forward_the_response() => _response.Response.StatusCode.ShouldEqual(StatusCodes.Status200OK);
}
