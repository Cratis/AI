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

    [Theory]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 0)]
    public async Task should_only_refuse_redirects_in_guarded_mode(bool guarded, bool reachable, int followed)
    {
        var backendRequests = 0;
        var locationRequests = 0;
        var authenticated = false;
        await using var location = CreateListener();
        location.Run(async context =>
        {
            Interlocked.Increment(ref locationRequests);
            await context.Response.WriteAsync("""{"object":"list","data":[{"id":"placement-control"}]}""");
        });
        await location.StartAsync(TestContext.Current.CancellationToken);
        var locationOrigin = location.Urls.Single();

        await using var backend = CreateListener();
        backend.Run(context =>
        {
            Interlocked.Increment(ref backendRequests);
            if (context.Request.Headers["x-api-key"] == TestKey)
            {
                authenticated = true;
                context.Response.Redirect($"{locationOrigin}/v1/models");
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }

            return Task.CompletedTask;
        });
        await backend.StartAsync(TestContext.Current.CancellationToken);
        var backendOrigin = backend.Urls.Single();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = backendOrigin,
            ["Cratis:AI:Egress:AllowedOrigins:0:Destinations:0"] = "127.0.0.1",
            ["Cratis:AI:Egress:AllowedOrigins:1:Origin"] = locationOrigin,
            ["Cratis:AI:Egress:AllowedOrigins:1:Destinations:0"] = "127.0.0.1"
        }).Build();
        var registrations = new ServiceCollection().AddSingleton<IConfiguration>(configuration);
        if (guarded)
        {
            registrations.AddGuardedCratisAIModelDiscovery(configuration);
        }

        await using var services = registrations.BuildServiceProvider();
        using var legacy = new HttpClient();
        var discovery = guarded ? services.GetRequiredService<ModelDiscovery>() : new ModelDiscovery(legacy);

        var result = await discovery.Probe(backendOrigin, TestKey, TestContext.Current.CancellationToken);

        result.Reachable.ShouldEqual(reachable);
        authenticated.ShouldBeTrue();
        backendRequests.ShouldEqual(2);
        locationRequests.ShouldEqual(followed);
        (await discovery.Probe(locationOrigin, TestKey, TestContext.Current.CancellationToken)).Reachable.ShouldBeTrue();
    }

    static WebApplication CreateListener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }
}
