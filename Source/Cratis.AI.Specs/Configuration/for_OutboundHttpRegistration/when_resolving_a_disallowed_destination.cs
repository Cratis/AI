// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_resolving_a_disallowed_destination : an_outbound_host
{
    readonly List<Exception> _refusals = [];

    async Task Because()
    {
        IPAddress[][] answers =
        [
            [],
            [IPAddress.Parse("::ffff:10.0.0.1")],
            [PublicAddress, IPAddress.Loopback],
            [IPAddress.Parse("169.254.169.254")],
            [IPAddress.Parse("168.63.129.16")],
            [IPAddress.Parse("fe80::1")],
            [IPAddress.Parse("ff02::1")],
            [IPAddress.IPv6Any],
            [IPAddress.Parse("2002::1")]
        ];
        var next = 0;
        using var client = new HttpClient(Handler(ConfigurationFor("https://models.invalid"), _ => Task.FromResult(answers[next++])));
        foreach (var _ in answers)
        {
            _refusals.Add(await Catch.Exception(() => client.GetAsync("https://models.invalid/v1/models")));
        }
    }

    [Fact] void should_refuse_every_answer() => _refusals.OfType<HttpRequestException>().Count().ShouldEqual(9);
    [Fact] void should_resolve_each_connection_only_once() => Resolved.Count.ShouldEqual(9);
    [Fact] void should_not_connect_to_any_answer() => Connected.Count.ShouldEqual(0);
}
