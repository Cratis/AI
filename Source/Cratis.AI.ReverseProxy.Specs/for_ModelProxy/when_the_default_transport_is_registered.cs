// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_the_default_transport_is_registered : Specification
{
    const string FixtureKey = "fixture-key";
    int _backendRequests;
    int _locationRequests;
    int _locationRequestsAfterRedirect;
    bool _authenticated;
    bool _receivedCookie;
    HttpStatusCode _redirectStatus;
    HttpStatusCode _secondStatus;
    HttpStatusCode _locationStatus;

    async Task Because()
    {
        await using var location = CreateListener();
        location.Run(context =>
        {
            Interlocked.Increment(ref _locationRequests);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
        await location.StartAsync();
        var locationOrigin = location.Urls.Single();

        await using var backend = CreateListener();
        backend.Run(context =>
        {
            if (Interlocked.Increment(ref _backendRequests) == 1)
            {
                _authenticated = context.Request.Method == HttpMethods.Post && context.Request.Path == "/v1/messages" &&
                    context.Request.Headers["x-api-key"] == FixtureKey;
                context.Response.Cookies.Append("example", "1");
                context.Response.Redirect($"{locationOrigin}/v1/messages", permanent: false, preserveMethod: true);
            }
            else
            {
                _receivedCookie = context.Request.Cookies.ContainsKey("example");
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            }

            return Task.CompletedTask;
        });
        await backend.StartAsync();
        var backendOrigin = backend.Urls.Single();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = backendOrigin,
            ["Cratis:AI:Egress:AllowedOrigins:0:Destinations:0"] = "127.0.0.1",
            ["Cratis:AI:Egress:AllowedOrigins:1:Origin"] = locationOrigin,
            ["Cratis:AI:Egress:AllowedOrigins:1:Destinations:0"] = "127.0.0.1"
        }).Build();
        using var unrelatedClient = new HttpClient(new RejectingHandler());
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(unrelatedClient)
            .AddCratisAIModelDiscovery()
            .AddCratisAIReverseProxy()
            .BuildServiceProvider();
        var transport = services.GetRequiredService<IModelTransport>();
        _redirectStatus = await Send(transport, backendOrigin);
        _locationRequestsAfterRedirect = Volatile.Read(ref _locationRequests);
        _secondStatus = await Send(transport, backendOrigin);
        _locationStatus = await Send(transport, locationOrigin);
    }

    [Fact] void should_send_the_authenticated_generation_request_to_the_selected_backend() => _authenticated.ShouldBeTrue();
    [Fact] void should_return_the_redirect_response() => _redirectStatus.ShouldEqual(HttpStatusCode.TemporaryRedirect);
    [Fact] void should_not_follow_the_location_even_when_it_is_allowed() => _locationRequestsAfterRedirect.ShouldEqual(0);
    [Fact] void should_reach_the_location_when_explicitly_selected() => (_locationStatus, _locationRequests).ShouldEqual((HttpStatusCode.NoContent, 1));
    [Fact] void should_not_replay_a_backend_cookie() => (_secondStatus, _receivedCookie).ShouldEqual((HttpStatusCode.NoContent, false));

    static WebApplication CreateListener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }

    static async Task<HttpStatusCode> Send(IModelTransport transport, string origin)
    {
        var endpoint = new ModelEndpoint("test", "Test", origin, AIProtocol.Anthropic, [], FixtureKey);
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://test.models.proxy/v1/messages");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await transport.Send(endpoint, request, timeout.Token);
        return response.StatusCode;
    }

    sealed class RejectingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The unrelated client must not receive the proxy's requests.");
    }
}
