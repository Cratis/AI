// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;
using Cratis.AI.ReverseProxy.Routing;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Configuration;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_configuration_is_read_during_a_registry_change : Specification
{
    IProxyConfig _config;

    void Because()
    {
        using var previous = new CancellationTokenSource();
        using var current = new CancellationTokenSource();
        var registry = Substitute.For<IModelEndpoints>();
        var before = new ModelEndpoint("before", "Before", "http://backend.invalid", AIProtocol.OpenAI, []);
        var after = before with { Id = "after", Name = "After" };
        registry.GetChangeToken().Returns(_ => new CancellationChangeToken(previous.IsCancellationRequested ? current.Token : previous.Token));
        registry.All.Returns(_ =>
        {
            if (previous.IsCancellationRequested)
            {
                return [after];
            }

            previous.Cancel();
            return [before];
        });

        _config = new ModelProxyConfigProvider(registry, new()).GetConfig();
    }

    [Fact]
    void should_not_publish_old_destinations_with_a_current_change_token()
    {
        var addresses = _config.Clusters.SelectMany(cluster => cluster.Destinations.Values).Select(destination => destination.Address);
        Assert.True(_config.ChangeToken.HasChanged || addresses.SequenceEqual([ModelEndpointHosts.AddressOf("after")]));
    }
}
