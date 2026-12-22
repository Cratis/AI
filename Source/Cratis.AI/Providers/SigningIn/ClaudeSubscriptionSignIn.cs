// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.Refreshing;
using Cratis.Arc.Authorization;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// Command for offering a sign-in to a Claude subscription for an Anthropic provider.
/// <para>
/// This is the alternative to pasting a token from <c>claude setup-token</c>: the person signs in to
/// claude.ai, pastes back the code Anthropic shows, and Cratis AI keeps the resulting credential
/// current by refreshing it. The offer is recorded - its verifier encrypted - so that the code can be
/// redeemed by whichever replica receives it, and after a restart.
/// </para>
/// </summary>
/// <param name="Provider">The provider being signed in.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record StartClaudeSubscriptionSignIn(AIProviderId Provider) : ICanProvideEventSourceId
{
    /// <summary>
    /// How long an offer can be redeemed - long enough to find a browser and sign in, short enough
    /// that a verifier does not outlive its purpose.
    /// </summary>
    public static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(15);

    /// <inheritdoc/>
    public EventSourceId GetEventSourceId() => (EventSourceId)Provider;

    /// <summary>
    /// Handles the command by building the address to sign in at and recording the offer, replacing any
    /// earlier one that was not finished.
    /// </summary>
    /// <param name="current">The provider being signed in - <see langword="null"/> when there is none.</param>
    /// <param name="tokens">Builds the address to sign in at.</param>
    /// <param name="timeProvider">The clock the offer expires by.</param>
    /// <returns>Where to sign in and the recorded offer, or a validation error.</returns>
    public Result<(ClaudeSubscriptionSignInOffer, ClaudeSubscriptionSignInOffered), ValidationResult> Handle(
        ConfiguredAIProvider? current,
        IClaudeSubscriptionTokens tokens,
        TimeProvider timeProvider)
    {
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("Only an Anthropic provider can be signed in to a Claude subscription");
        }

        var authorization = tokens.BeginSignIn();
        var expiresAt = timeProvider.GetUtcNow().Add(OfferLifetime);
        return (
            new ClaudeSubscriptionSignInOffer(authorization.AuthorizationUrl, expiresAt),
            new ClaudeSubscriptionSignInOffered(authorization.Verifier, authorization.State, expiresAt));
    }
}

/// <summary>
/// Command for finishing a Claude subscription sign-in with the code Anthropic showed the person.
/// </summary>
/// <param name="Provider">The provider being signed in.</param>
/// <param name="Code">What the person pasted: the code Anthropic showed, or the whole address it sent them to.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record CompleteClaudeSubscriptionSignIn(AIProviderId Provider, string Code) : ICanProvideEventSourceId
{
    /// <inheritdoc/>
    public EventSourceId GetEventSourceId() => (EventSourceId)Provider;

    /// <summary>
    /// Handles the command by redeeming the code with the offer it was issued for, and recording the
    /// credential it buys.
    /// </summary>
    /// <param name="current">The provider being signed in - <see langword="null"/> when there is none.</param>
    /// <param name="pending">The offer the provider is waiting on - <see langword="null"/> when there is none.</param>
    /// <param name="tokens">Redeems the code with Anthropic.</param>
    /// <param name="timeProvider">The clock offers expire by.</param>
    /// <returns>The events, or a validation error.</returns>
    public async Task<Result<IEnumerable<object>, ValidationResult>> Handle(
        ConfiguredAIProvider? current,
        PendingClaudeSubscriptionSignIn? pending,
        IClaudeSubscriptionTokens tokens,
        TimeProvider timeProvider)
    {
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("Only an Anthropic provider can be signed in to a Claude subscription");
        }

        if (pending is null || pending.ExpiresAt <= timeProvider.GetUtcNow() || !pending.Verifier.IsReleased)
        {
            return ValidationResult.Error("There is no sign-in waiting for this provider any more - it expired or was already used. Start another one.");
        }

        var (code, state) = ClaudeSignInCode.Parse(Code);
        if (string.IsNullOrWhiteSpace(code))
        {
            return ValidationResult.Error("Paste the code Anthropic shows after you sign in.");
        }

        if (state is not null && state != pending.State)
        {
            return ValidationResult.Error("That code belongs to a different sign-in. Paste the code from the page the latest Sign in with Claude link opened.");
        }

        var credential = await tokens.CompleteSignIn(new ClaudeAuthorization(string.Empty, pending.State, pending.Verifier.Value), code);
        if (credential is null)
        {
            return ValidationResult.Error("Anthropic did not accept the code. Codes can be used once and only for a short while - start another sign-in.");
        }

        return Result<IEnumerable<object>, ValidationResult>.Success(
        [
            new ClaudeSubscriptionSignedIn(credential.ToApiKey()),
            new ClaudeSubscriptionCredentialConfigured(credential.ExpiresAt)
        ]);
    }
}

/// <summary>
/// What a person needs to sign a provider in to their Claude subscription.
/// </summary>
/// <param name="AuthorizationUrl">Where to sign in. Not a secret: it carries only the hash of the verifier that redeems the code.</param>
/// <param name="ExpiresAt">When the offer stops being redeemable.</param>
public record ClaudeSubscriptionSignInOffer(string AuthorizationUrl, DateTimeOffset ExpiresAt);

/// <summary>
/// Event raised when somebody started signing an Anthropic provider in to a Claude subscription. It holds
/// what redeems the code Anthropic will show them; a later offer replaces it, and signing in ends it.
/// </summary>
/// <param name="Verifier">The PKCE verifier that redeems the code, encrypted in the event log.</param>
/// <param name="State">The state Anthropic echoes back with the code. Not a secret: it is in the address to sign in at.</param>
/// <param name="ExpiresAt">When the offer stops being redeemable.</param>
[EventType]
public record ClaudeSubscriptionSignInOffered(ClaudeSignInVerifier Verifier, string State, DateTimeOffset ExpiresAt);

/// <summary>
/// Event raised when an Anthropic provider was signed in to a Claude subscription, replacing whatever
/// credential it held. Later refreshes of the same sign-in are <see cref="ClaudeSubscriptionCredentialRefreshed"/>.
/// </summary>
/// <param name="ApiKey">The credential the sign-in produced, in its stored form.</param>
[EventType]
public record ClaudeSubscriptionSignedIn(AIProviderApiKey ApiKey);
