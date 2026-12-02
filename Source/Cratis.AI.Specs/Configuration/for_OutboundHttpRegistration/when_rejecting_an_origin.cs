// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_rejecting_an_origin : an_outbound_host
{
    readonly List<Exception> _refusals = [];

    async Task Because()
    {
        using var client = new HttpClient(Handler(ConfigurationFor("https://models.invalid"), _ => Task.FromResult<IPAddress[]>([PublicAddress])));
        using var wrongScheme = new HttpRequestMessage(HttpMethod.Get, "http://models.invalid/");
        using var wrongPort = new HttpRequestMessage(HttpMethod.Get, "https://models.invalid:8443/");
        using var userInfo = new HttpRequestMessage(HttpMethod.Get, "https://user@models.invalid/");
        using var fragment = new HttpRequestMessage(HttpMethod.Get, "https://models.invalid/#fragment");
        using var ambiguousAuthority = new HttpRequestMessage(HttpMethod.Get, "https://models.invalid:/");
        using var hostOverride = new HttpRequestMessage(HttpMethod.Get, "https://models.invalid/");
        hostOverride.Headers.Host = "another.invalid";
        using var quic = new HttpRequestMessage(HttpMethod.Get, "https://models.invalid/") { Version = HttpVersion.Version30 };

        foreach (var request in new[] { wrongScheme, wrongPort, userInfo, fragment, ambiguousAuthority, hostOverride, quic })
        {
            _refusals.Add(await Catch.Exception(() => client.SendAsync(request)));
        }
    }

    [Fact] void should_refuse_every_request() => _refusals.OfType<HttpRequestException>().Count().ShouldEqual(7);
    [Fact] void should_not_resolve_any_host() => Resolved.Count.ShouldEqual(0);
    [Fact] void should_not_open_any_socket() => Connected.Count.ShouldEqual(0);
}
