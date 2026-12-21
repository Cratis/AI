// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens.when_refreshing;

/// <summary>
/// Anthropic retires a refresh token as it is spent. Accepting an answer without the rotated one
/// would store a credential that can never be refreshed again.
/// </summary>
public class and_anthropic_answers_without_a_refresh_token : given.a_token_endpoint
{
    ClaudeSubscriptionCredential? _result;

    void Establish() => _answer = Answer(HttpStatusCode.OK, """{"access_token":"sk-ant-oat01-access","expires_in":28800}""");

    async Task Because() => _result = await _tokens.Refresh(new("old-access", "old-refresh", 0));

    [Fact] void should_not_answer_a_credential() => _result.ShouldBeNull();
}
