// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_pinning_a_metadata_destination : an_outbound_host
{
    [Theory]
    [InlineData("169.254.169.254")]
    [InlineData("fd00:ec2::254")]
    public void should_reject_the_pin_at_registration(string pin)
    {
        var configuration = ConfigurationFor("https://models.invalid", pin);
        var exception = Catch.Exception(() => new ServiceCollection().AddGuardedCratisAIModelDiscovery(configuration));
        exception.ShouldBeOfExactType<InvalidOperationException>();
    }
}
