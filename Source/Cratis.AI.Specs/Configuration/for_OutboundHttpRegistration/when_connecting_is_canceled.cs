// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_connecting_is_canceled : an_outbound_host
{
    readonly TaskCompletionSource _resolverCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Exception? _failure;

    async Task Because()
    {
        var handler = Handler(ConfigurationFor("https://models.invalid"), ResolveUntilCanceled);
        ((SocketsHttpHandler)handler.InnerHandler!).ConnectTimeout = TimeSpan.FromSeconds(1);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        _failure = await Catch.Exception(() => client.GetAsync("https://models.invalid"));
        await _resolverCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact] void should_cancel_the_resolver() => _resolverCanceled.Task.IsCompletedSuccessfully.ShouldBeTrue();
    [Fact] void should_fail_the_request() => (_failure is OperationCanceledException || _failure is HttpRequestException).ShouldBeTrue();
    [Fact] void should_not_attempt_a_connection() => Connected.Count.ShouldEqual(0);

    async Task<IPAddress[]> ResolveUntilCanceled(CancellationToken cancellationToken)
    {
        await using var registration = cancellationToken.Register(() => _resolverCanceled.TrySetResult());
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return [PublicAddress];
    }
}
