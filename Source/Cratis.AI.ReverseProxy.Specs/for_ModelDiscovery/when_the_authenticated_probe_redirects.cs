// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.ReverseProxy.Discovery.for_ModelDiscovery;

public class when_the_authenticated_probe_redirects : Specification
{
    const string TestKey = "fixture-key";
    int _backendRequests;
    int _locationRequests;
    bool _authenticated;
    DiscoveryResult _result = null!;
    DiscoveryResult _directResult = null!;
    int _locationRequestsAfterRedirect;

    async Task Because()
    {
        await using var location = CreateListener();
        location.Run(async context =>
        {
            Interlocked.Increment(ref _locationRequests);
            await context.Response.WriteAsync("""{"object":"list","data":[{"id":"placement-control"}]}""");
        });
        await location.StartAsync();
        var locationOrigin = location.Urls.Single();

        await using var backend = CreateListener();
        backend.Run(context =>
        {
            Interlocked.Increment(ref _backendRequests);
            if (context.Request.Headers["x-api-key"] == TestKey)
            {
                _authenticated = true;
                context.Response.Redirect($"{locationOrigin}/v1/models");
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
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
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddCratisAIModelDiscovery()
            .BuildServiceProvider();
        var discovery = services.GetRequiredService<ModelDiscovery>();
        _result = await discovery.Probe(backendOrigin, TestKey, CancellationToken.None);
        _locationRequestsAfterRedirect = _locationRequests;
        _directResult = await discovery.Probe(locationOrigin, TestKey, CancellationToken.None);
    }

    [Fact] void should_report_that_discovery_failed() => _result.Reachable.ShouldBeFalse();
    [Fact] void should_reach_the_authenticated_probe() => _authenticated.ShouldBeTrue();
    [Fact] void should_stop_probing_the_backend_at_the_redirect() => _backendRequests.ShouldEqual(2);
    [Fact] void should_not_send_any_request_to_the_other_allowed_origin() => _locationRequestsAfterRedirect.ShouldEqual(0);
    [Fact] void should_reach_the_location_when_explicitly_selected() => _directResult.Reachable.ShouldBeTrue();

    static WebApplication CreateListener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }
}
