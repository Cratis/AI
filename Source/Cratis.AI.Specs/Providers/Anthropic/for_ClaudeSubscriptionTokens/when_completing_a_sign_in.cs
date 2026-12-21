// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json.Nodes;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens;

public class when_completing_a_sign_in : given.a_token_endpoint
{
    static readonly ClaudeAuthorization _authorization = new("https://claude.ai/oauth/authorize?x", "the-state", "the-verifier");
    ClaudeSubscriptionCredential? _result;
    JsonObject _sent = null!;

    void Establish() => _answer = Answer(HttpStatusCode.OK, """{"access_token":"sk-ant-oat01-access","refresh_token":"sk-ant-ort01-refresh","expires_in":28800}""");

    async Task Because()
    {
        _result = await _tokens.CompleteSignIn(_authorization, "the-code");
        _sent = (JsonObject)JsonNode.Parse(_bodies.Single())!;
    }

    [Fact] void should_exchange_at_the_token_endpoint() => _requests.Single().RequestUri!.ToString().ShouldEqual(ClaudeSubscriptionTokens.TokenUrl);
    [Fact] void should_send_the_code() => _sent["code"]!.GetValue<string>().ShouldEqual("the-code");
    [Fact] void should_prove_it_started_the_sign_in() => _sent["code_verifier"]!.GetValue<string>().ShouldEqual("the-verifier");
    [Fact] void should_send_the_state() => _sent["state"]!.GetValue<string>().ShouldEqual("the-state");
    [Fact] void should_answer_the_access_token() => _result!.Access.ShouldEqual("sk-ant-oat01-access");
    [Fact] void should_answer_the_refresh_token() => _result!.Refresh.ShouldEqual("sk-ant-ort01-refresh");

    [Fact]
    void should_expire_a_little_before_anthropic_says() =>
        (_result!.ExpiresAt < DateTimeOffset.UtcNow.AddHours(8) && _result.ExpiresAt > DateTimeOffset.UtcNow.AddHours(7)).ShouldBeTrue();
}
