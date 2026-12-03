// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Forwarder;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_using_a_guarded_custom_transport : given.an_in_memory_proxy
{
    [Theory]
    [InlineData("http://backend.invalid", StatusCodes.Status200OK, 1)]
    [InlineData("http://backend.invalid:8080", StatusCodes.Status502BadGateway, 0)]
    [InlineData("http://other.invalid", StatusCodes.Status502BadGateway, 0)]
    public async Task should_only_handoff_an_approved_backend(string backend, int status, int sends)
    {
        _endpoints.Set(_endpoint with { BaseUrl = backend });
        BuildProxy(registerProxy: services => services
            .AddGuardedCratisAIReverseProxy(Policy())
            .AddGuardedCratisAIModelTransport((_, _) => _transport));
        await using var body = new MemoryStream("""{"model":"llama3"}"""u8.ToArray());

        var response = await Send(HttpMethods.Post, "/ai/v1/chat/completions", body);

        response.Response.StatusCode.ShouldEqual(status);
        await _transport.Received(sends).Send(Arg.Any<ModelEndpoint>(), Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_reject_an_unattested_transport(bool registerAfterGuard)
    {
        var builder = WebApplication.CreateSlimBuilder();
        if (!registerAfterGuard)
        {
            builder.Services.AddSingleton(_transport);
        }

        builder.Services.AddGuardedCratisAIReverseProxy(Policy());
        if (registerAfterGuard)
        {
            builder.Services.AddSingleton(_transport);
        }

        using var services = builder.Services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(services.GetRequiredService<IForwarderHttpClientFactory>);
    }

    static IConfiguration Policy() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = "http://backend.invalid",
        ["Cratis:AI:Egress:AllowedOrigins:0:Destinations:0"] = "127.0.0.1"
    }).Build();
}
