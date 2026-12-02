// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.ReverseProxy.Discovery.for_ModelDiscovery;

public class when_the_probe_would_change_origin : Specification
{
    DiscoveryResult _refused = null!;
    DiscoveryResult _approved = null!;
    int _requests;
    int _requestsAfterRefusal;

    async Task Because()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var backend = builder.Build();
        backend.Run(async context =>
        {
            Interlocked.Increment(ref _requests);
            await context.Response.WriteAsync("""{"object":"list","data":[{"id":"example-model"}]}""");
        });
        await backend.StartAsync();

        var other = new Uri(backend.Urls.Single());
        const string configured = "http://127.0.0.1:1";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = configured,
            ["Cratis:AI:Egress:AllowedOrigins:0:Destinations:0"] = "127.0.0.1",
            ["Cratis:AI:Egress:AllowedOrigins:1:Origin"] = other.GetLeftPart(UriPartial.Authority),
            ["Cratis:AI:Egress:AllowedOrigins:1:Destinations:0"] = "127.0.0.1"
        }).Build();
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(config)
            .AddCratisAIModelDiscovery()
            .BuildServiceProvider();
        var discovery = services.GetRequiredService<ModelDiscovery>();

        _refused = await discovery.Probe($"{configured}//{other.Authority}/mount", "synthetic-key", CancellationToken.None);
        _requestsAfterRefusal = _requests;
        _approved = await discovery.Probe(other.AbsoluteUri, "synthetic-key", CancellationToken.None);
    }

    [Fact] void should_refuse_the_probe_that_changes_origin() => _refused.Reachable.ShouldBeFalse();
    [Fact] void should_send_no_request_to_the_other_allowed_origin() => _requestsAfterRefusal.ShouldEqual(0);
    [Fact] void should_discover_models_when_the_same_origin_is_explicitly_selected() => _approved.Models.Select(model => model.Name).ShouldContainOnly(["example-model"]);
}
