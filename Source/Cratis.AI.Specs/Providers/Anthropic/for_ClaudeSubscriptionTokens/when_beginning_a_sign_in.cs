// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionTokens;

/// <summary>
/// The address is shown to a person and may end up in a browser history, so it must carry only the
/// hash of the verifier - the verifier is what redeems the code.
/// </summary>
public class when_beginning_a_sign_in : given.a_token_endpoint
{
    ClaudeAuthorization _authorization = null!;
    Dictionary<string, string> _query = null!;

    void Because()
    {
        _authorization = _tokens.BeginSignIn();
        _query = new Uri(_authorization.AuthorizationUrl).Query.TrimStart('?').Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
    }

    [Fact] void should_send_the_person_to_claude() => _authorization.AuthorizationUrl.StartsWith(ClaudeSubscriptionTokens.AuthorizeUrl, StringComparison.Ordinal).ShouldBeTrue();
    [Fact] void should_ask_anthropic_to_show_the_code() => _query["redirect_uri"].ShouldEqual(ClaudeSubscriptionTokens.RedirectUrl);
    [Fact] void should_carry_the_state() => _query["state"].ShouldEqual(_authorization.State);

    [Fact]
    void should_carry_the_hash_of_the_verifier() =>
        _query["code_challenge"].ShouldEqual(Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(_authorization.Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_'));

    [Fact] void should_not_carry_the_verifier() => _authorization.AuthorizationUrl.Contains(_authorization.Verifier).ShouldBeFalse();
    [Fact] void should_ask_for_inference() => _query["scope"].ShouldContain("user:inference");
}
