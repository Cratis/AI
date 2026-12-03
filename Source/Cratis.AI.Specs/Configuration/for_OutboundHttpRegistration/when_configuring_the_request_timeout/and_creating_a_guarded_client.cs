// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration.when_configuring_the_request_timeout;

public class and_creating_a_guarded_client : Specification
{
    [Theory]
    [InlineData(null, 100_000)]
    [InlineData("00:06:30", 390_000)]
    [InlineData("-00:00:00.001", -1)]
    public void should_apply_the_host_request_timeout(string? value, int expectedMilliseconds)
    {
        var settings = new Dictionary<string, string?>();
        if (value is not null)
        {
            settings.Add("Cratis:AI:Egress:RequestTimeout", value);
        }

        using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .AddCratisAI(_ => { })
            .BuildServiceProvider();

        using var client = OutboundHttpRegistration.CreateClient(provider);
        client.Timeout.ShouldEqual(TimeSpan.FromMilliseconds(expectedMilliseconds));
    }
}
