// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSignInCode.when_parsing;

public class the_code_alone : Specification
{
    (string? Code, string? State) _parsed;

    void Because() => _parsed = ClaudeSignInCode.Parse(" the-code ");

    [Fact] void should_read_the_code() => _parsed.Code.ShouldEqual("the-code");
    [Fact] void should_have_no_state() => _parsed.State.ShouldBeNull();
}
