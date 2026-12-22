// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Arc.Validation;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.given;

public class a_provider_waiting_on_a_sign_in : Specification
{
    protected static readonly ClaudeSubscriptionCredential _credential = new("sk-ant-oat01-access", "sk-ant-ort01-refresh", 1_800_000_000_000);
    protected static readonly DateTimeOffset _now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset _expiresAt = _now.AddMinutes(10);
    protected readonly AIProviderId _provider = AIProviderId.New();
    protected IClaudeSubscriptionTokens _tokens = null!;
    protected Clock _clock = null!;
    protected ConfiguredAIProvider _current = null!;
    protected PendingClaudeSubscriptionSignIn? _pending;
    protected Result<IEnumerable<object>, ValidationResult> _result;

    void Establish()
    {
        _tokens = Substitute.For<IClaudeSubscriptionTokens>();
        _tokens.CompleteSignIn(
                Arg.Is<ClaudeAuthorization>(authorization => authorization.State == "the-state" && authorization.Verifier == "the-verifier"),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<string>(1) == "the-code" ? _credential : null);
        _clock = new Clock { Now = _now };
        _current = new ConfiguredAIProvider(_provider, AIProviderType.Anthropic, string.Empty);
        _pending = new(_provider, "the-verifier", "the-state", _expiresAt);
    }

    protected async Task Complete(string pasted) =>
        _result = await new CompleteClaudeSubscriptionSignIn(_provider, pasted).Handle(_current, _pending, _tokens, _clock);

    protected string Error => _result.TryGetError(out var error) ? error.Message : string.Empty;

    protected IEnumerable<object> Events => _result.TryGetResult(out var events) ? events : [];

    protected sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
