// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_using_a_host_exception : an_outbound_host
{
    static readonly IPAddress _firstPin = IPAddress.Parse("127.0.0.1");
    static readonly IPAddress _secondPin = IPAddress.Parse("127.0.0.2");
    Exception? _approvedConnectionFailure;
    Exception? _outOfRangeFailure;

    async Task Because()
    {
        const string origin = "http://models.invalid:8087";
        var next = 0;
        using var client = new HttpClient(Handler(
            ConfigurationFor(origin, "127.0.0.0/29"),
            _ => Task.FromResult<IPAddress[]>(next++ == 0 ? [_firstPin, _secondPin] : [_firstPin, IPAddress.Parse("127.0.0.8")]),
            (_, _) => throw new SocketException((int)SocketError.ConnectionRefused)));

        _approvedConnectionFailure = await Catch.Exception(() => client.GetAsync(origin));
        _outOfRangeFailure = await Catch.Exception(() => client.GetAsync(origin));
    }

    [Fact] void should_attempt_the_pinned_addresses_only() => Connected.ShouldContainOnly([new IPEndPoint(_firstPin, 8087), new IPEndPoint(_secondPin, 8087)]);
    [Fact] void should_not_resolve_again_between_retries_from_the_same_answer() => Resolved.Count.ShouldEqual(2);
    [Fact] void should_fail_if_neither_pinned_address_accepts_a_connection() => _approvedConnectionFailure.ShouldBeOfExactType<HttpRequestException>();
    [Fact] void should_refuse_a_mixed_answer_even_when_one_address_is_pinned() => _outOfRangeFailure.ShouldBeOfExactType<HttpRequestException>();
}
