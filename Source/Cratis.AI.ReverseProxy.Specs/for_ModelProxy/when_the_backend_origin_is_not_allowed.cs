// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_the_backend_origin_is_not_allowed : given.a_proxy_in_front_of_a_backend
{
    HttpStatusCode _status;
    string _body;

    protected override string AllowedBackendOrigin => new UriBuilder(BackendAddress) { Scheme = "https" }.Uri.GetLeftPart(UriPartial.Authority);

    async Task Because()
    {
        using var request = Post("/ai/v1/chat/completions", """{"model":"llama3"}""");
        using var response = await _client.SendAsync(request);
        _status = response.StatusCode;
        _body = await response.Content.ReadAsStringAsync();
    }

    [Fact] void should_not_open_a_connection_to_the_backend() => BackendConnections.ShouldEqual(0);
    [Fact] void should_fail_closed_without_a_response_body() => (_status, _body).ShouldEqual((HttpStatusCode.BadGateway, string.Empty));
}
