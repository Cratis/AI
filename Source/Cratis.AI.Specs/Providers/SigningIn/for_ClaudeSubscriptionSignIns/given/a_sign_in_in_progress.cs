// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Arc.Tenancy;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSubscriptionSignIns.given;

public class a_sign_in_in_progress : Specification
{
    protected static readonly ClaudeAuthorization _authorization = new("https://claude.ai/oauth/authorize?state=the-state", "the-state", "the-verifier");
    protected static readonly ClaudeSubscriptionCredential _credential = new("sk-ant-oat01-access", "sk-ant-ort01-refresh", 1);
    protected readonly AIProviderId _provider = AIProviderId.New();
    protected IClaudeSubscriptionTokens _tokens = null!;
    protected Clock _clock = null!;
    protected ClaudeSubscriptionSignIns _signIns = null!;
    protected ClaudeSubscriptionSignInOffer _offer = null!;

    void Establish()
    {
        _tokens = Substitute.For<IClaudeSubscriptionTokens>();
        _tokens.BeginSignIn().Returns(_authorization);
        _tokens.CompleteSignIn(_authorization, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<string>(1) == "the-code" ? _credential : null);
        var tenants = Substitute.For<ITenantIdAccessor>();
        tenants.Current.Returns(new TenantId("tenant"));
        _clock = new Clock { Now = DateTimeOffset.UtcNow };
        _signIns = new(_tokens, tenants, _clock, Substitute.For<ILogger<ClaudeSubscriptionSignIns>>());
        _offer = _signIns.Begin(_provider);
    }

    protected sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    protected static string? ErrorOf(Result<ClaudeSubscriptionCredential, string> result) => result.TryGetError(out var error) ? error : null;
}
