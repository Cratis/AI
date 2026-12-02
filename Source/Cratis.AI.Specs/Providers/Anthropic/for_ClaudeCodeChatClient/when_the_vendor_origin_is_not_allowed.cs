// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using Cratis.AI.Egress;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeCodeChatClient;

public class when_the_vendor_origin_is_not_allowed : Specification
{
    readonly IClaudeCodeStreamingProcess _process = Substitute.For<IClaudeCodeStreamingProcess>();
    Exception? _failure;

    async Task Because()
    {
        var policy = new OutboundOptions(null);
        using var client = new ClaudeCodeChatClient(_process, policy.IsAllowed, "fixture-key", "sonnet");
        _failure = await Catch.Exception(() => client.GetResponseAsync([new(ChatRole.User, "Hello")]));
    }

    [Fact] void should_refuse_chat() => _failure.ShouldBeOfExactType<ClaudeCodeConversationFailed>();
    [Fact] void should_not_run_the_child() => _process.DidNotReceive().Run(Arg.Any<ProcessStartInfo>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}
