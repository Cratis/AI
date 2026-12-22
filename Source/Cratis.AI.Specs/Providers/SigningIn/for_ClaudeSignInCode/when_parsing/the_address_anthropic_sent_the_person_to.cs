// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSignInCode.when_parsing;

public class the_address_anthropic_sent_the_person_to : Specification
{
    (string? Code, string? State) _parsed;

    void Because() => _parsed = ClaudeSignInCode.Parse("https://platform.claude.com/oauth/code/callback?code=the%2Dcode&state=the-state");

    [Fact] void should_read_the_code() => _parsed.Code.ShouldEqual("the-code");
    [Fact] void should_read_the_state() => _parsed.State.ShouldEqual("the-state");
}
