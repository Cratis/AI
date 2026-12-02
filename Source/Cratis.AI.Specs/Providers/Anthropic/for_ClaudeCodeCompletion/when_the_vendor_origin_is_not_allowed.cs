// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using Cratis.AI.Agents;
using Cratis.AI.Egress;
using Cratis.AI.LanguageModels;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeCodeCompletion;

public class when_the_vendor_origin_is_not_allowed : Specification
{
    readonly IClaudeCodeProcess _process = Substitute.For<IClaudeCodeProcess>();
    LanguageModelResult _result = null!;

    async Task Because()
    {
        var policy = new OutboundOptions(null);
        using var completion = new ClaudeCodeCompletion(_process, policy.IsAllowed);
        _result = await completion.Complete("Analyze this", "fixture-key", "sonnet", Effort.High, CancellationToken.None);
    }

    [Fact] void should_refuse_completion() => _result.Succeeded.ShouldBeFalse();
    [Fact] void should_not_run_the_child() => _process.DidNotReceive().Run(Arg.Any<ProcessStartInfo>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}
