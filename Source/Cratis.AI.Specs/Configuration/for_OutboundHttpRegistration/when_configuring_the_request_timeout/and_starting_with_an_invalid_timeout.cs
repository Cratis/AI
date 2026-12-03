// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration.when_configuring_the_request_timeout;

public class and_starting_with_an_invalid_timeout : Specification
{
    [Theory]
    [InlineData(":0", "00:01:40")]
    [InlineData("", "")]
    [InlineData("", "not a duration")]
    [InlineData("", "00:00:00")]
    [InlineData("", "-00:00:01")]
    [InlineData("", "25.00:00:00")]
    public async Task should_refuse_to_start(string keySuffix, string value)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"Cratis:AI:Egress:RequestTimeout{keySuffix}"] = value
        });
        builder.Services.AddCratisAIModelDiscovery();
        using var host = builder.Build();

        var failure = await Catch.Exception(() => host.StartAsync(TestContext.Current.CancellationToken));
        failure.ShouldBeOfExactType<InvalidOperationException>();
    }
}
