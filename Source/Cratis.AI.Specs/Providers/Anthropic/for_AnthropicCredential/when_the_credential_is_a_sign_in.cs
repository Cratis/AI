// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.Anthropic.for_AnthropicCredential;

/// <summary>
/// Everything that spends an Anthropic credential sends what Normalize answers, so a sign-in must
/// answer its access token there - never the record with its refresh token in it.
/// </summary>
public class when_the_credential_is_a_sign_in : Specification
{
    static readonly AIProviderApiKey _signIn = new ClaudeSubscriptionCredential("sk-ant-oat01-access", "sk-ant-ort01-refresh", 0).ToApiKey();

    [Fact] void should_send_the_access_token() => AnthropicCredential.Normalize(_signIn).Value.ShouldEqual("sk-ant-oat01-access");
    [Fact] void should_count_as_an_oauth_token() => AnthropicCredential.IsOAuthToken(_signIn).ShouldBeTrue();
    [Fact] void should_count_as_a_sign_in() => AnthropicCredential.IsSignIn(_signIn).ShouldBeTrue();
    [Fact] void should_not_count_a_setup_token_as_a_sign_in() => AnthropicCredential.IsSignIn(new("sk-ant-oat01-setup")).ShouldBeFalse();

    [Fact]
    void should_authenticate_as_a_bearer_of_the_access_token() =>
        AnthropicCredential.HeadersFor(_signIn).ShouldContain(new KeyValuePair<string, string>("Authorization", "Bearer sk-ant-oat01-access"));
}
