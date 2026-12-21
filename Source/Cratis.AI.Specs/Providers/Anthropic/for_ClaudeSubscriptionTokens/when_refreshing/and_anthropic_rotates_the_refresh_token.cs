// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json.Nodes;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens.when_refreshing;

public class and_anthropic_rotates_the_refresh_token : given.a_token_endpoint
{
    ClaudeSubscriptionCredential? _result;

    void Establish() => _answer = Answer(HttpStatusCode.OK, """{"access_token":"new-access","refresh_token":"rotated-refresh","expires_in":28800}""");

    async Task Because() => _result = await _tokens.Refresh(new("old-access", "old-refresh", 0));

    [Fact] void should_spend_the_refresh_token() => JsonNode.Parse(_bodies.Single())!["refresh_token"]!.GetValue<string>().ShouldEqual("old-refresh");
    [Fact] void should_answer_the_rotated_refresh_token() => _result!.Refresh.ShouldEqual("rotated-refresh");
}
