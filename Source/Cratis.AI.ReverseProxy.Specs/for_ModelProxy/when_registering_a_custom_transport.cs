// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Transport;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Forwarder;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_registering_a_custom_transport : Specification
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void should_reject_the_forwarder_without_an_explicit_opt_out(bool registerBeforeProxy)
    {
        var transport = Substitute.For<IModelTransport>();
        var services = new ServiceCollection();
        if (registerBeforeProxy)
        {
            services.AddSingleton(transport);
        }

        services.AddCratisAIReverseProxy();
        if (!registerBeforeProxy)
        {
            services.AddSingleton(transport);
        }

        using var provider = services.BuildServiceProvider();
        Catch.Exception(() => provider.GetRequiredService<IForwarderHttpClientFactory>()).ShouldBeOfExactType<InvalidOperationException>();
    }
}
