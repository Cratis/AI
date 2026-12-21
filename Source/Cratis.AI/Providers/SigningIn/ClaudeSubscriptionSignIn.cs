// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Refreshing;
using Cratis.Arc.Authorization;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// Command for offering a sign-in to a Claude subscription for an Anthropic provider.
/// <para>
/// This is the alternative to pasting a token from <c>claude setup-token</c>: the person signs in to
/// claude.ai, pastes back the code Anthropic shows, and Cratis AI keeps the resulting credential
/// current by refreshing it. Nothing is recorded until the code is redeemed, because an offer nobody
/// takes up is not a fact about the provider.
/// </para>
/// </summary>
/// <param name="Provider">The provider being signed in.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record StartClaudeSubscriptionSignIn(AIProviderId Provider) : ICanProvideEventSourceId
{
    /// <inheritdoc/>
    public EventSourceId GetEventSourceId() => (EventSourceId)Provider;

    /// <summary>
    /// Handles the command by building the address to sign in at.
    /// </summary>
    /// <param name="current">The provider being signed in - <see langword="null"/> when there is none.</param>
    /// <param name="signIns">Runs the sign-in.</param>
    /// <returns>Where to sign in, or a validation error.</returns>
    public Result<ClaudeSubscriptionSignInOffer, ValidationResult> Handle(ConfiguredAIProvider? current, IClaudeSubscriptionSignIns signIns)
    {
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("Only an Anthropic provider can be signed in to a Claude subscription");
        }

        return signIns.Begin(Provider);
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
    /// Handles the command by redeeming the code and recording the credential it buys.
    /// </summary>
    /// <param name="current">The provider being signed in - <see langword="null"/> when there is none.</param>
    /// <param name="signIns">Runs the sign-in.</param>
    /// <returns>The events, or a validation error.</returns>
    public async Task<Result<IEnumerable<object>, ValidationResult>> Handle(ConfiguredAIProvider? current, IClaudeSubscriptionSignIns signIns)
    {
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("Only an Anthropic provider can be signed in to a Claude subscription");
        }

        var outcome = await signIns.Complete(Provider, Code ?? string.Empty);
        if (outcome.TryGetError(out var reason))
        {
            return ValidationResult.Error(reason);
        }

        if (!outcome.TryGetResult(out var credential))
        {
            return ValidationResult.Error("The sign-in could not be completed. Start another one.");
        }

        return Result<IEnumerable<object>, ValidationResult>.Success(
        [
            new ClaudeSubscriptionSignedIn(credential.ToApiKey()),
            new ClaudeSubscriptionCredentialConfigured(credential.ExpiresAt)
        ]);
    }
}

/// <summary>
/// Event raised when an Anthropic provider was signed in to a Claude subscription, replacing whatever
/// credential it held. Later refreshes of the same sign-in are <see cref="ClaudeSubscriptionCredentialRefreshed"/>.
/// </summary>
/// <param name="ApiKey">The credential the sign-in produced, in its stored form.</param>
[EventType]
public record ClaudeSubscriptionSignedIn(AIProviderApiKey ApiKey);
