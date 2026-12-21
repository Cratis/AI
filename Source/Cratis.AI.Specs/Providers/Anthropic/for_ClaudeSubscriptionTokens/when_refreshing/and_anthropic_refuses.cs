// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens.when_refreshing;

public class and_anthropic_refuses : given.a_token_endpoint
{
    ClaudeSubscriptionCredential? _result;

    void Establish() => _answer = Answer(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");

    async Task Because() => _result = await _tokens.Refresh(new("old-access", "old-refresh", 0));

    [Fact] void should_not_answer_a_credential() => _result.ShouldBeNull();
}
