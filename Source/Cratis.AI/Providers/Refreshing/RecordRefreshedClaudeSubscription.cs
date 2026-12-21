// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Monads;

namespace Cratis.AI.Providers.Refreshing;

/// <summary>
/// Decides what to record for a Claude subscription credential a refresh rotated. Not an endpoint:
/// only <see cref="ISubscriptionCredentials"/> records a refresh, under its revision check.
/// </summary>
/// <param name="Provider">The provider whose credential it is.</param>
/// <param name="Credential">The credential, in its stored form.</param>
public record RecordRefreshedClaudeSubscription(AIProviderId Provider, AIProviderApiKey Credential)
{
    /// <summary>
    /// Decides the events that record the credential and when its access token runs out.
    /// </summary>
    /// <param name="current">The provider - <see langword="null"/> when there is none.</param>
    /// <returns>The events, or a validation error.</returns>
    public Result<IEnumerable<object>, ValidationResult> Decide(ConfiguredAIProvider? current)
    {
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("Only an Anthropic provider holds a Claude subscription");
        }

        if (ClaudeSubscriptionCredential.TryParse(Credential) is not { } credential)
        {
            return ValidationResult.Error("The credential is not a complete Claude sign-in");
        }

        return Result<IEnumerable<object>, ValidationResult>.Success(
        [
            new ClaudeSubscriptionCredentialRefreshed(Credential),
            new ClaudeSubscriptionCredentialConfigured(credential.ExpiresAt)
        ]);
    }
}

/// <summary>
/// Event raised when an Anthropic provider's Claude sign-in was refreshed: Anthropic issued a new
/// access token and rotated the refresh token.
/// </summary>
/// <param name="ApiKey">The credential, in its stored form.</param>
[EventType]
public record ClaudeSubscriptionCredentialRefreshed(AIProviderApiKey ApiKey);

/// <summary>
/// Event raised beside a Claude sign-in or refresh, carrying what the provider list shows about the
/// credential - never the credential itself.
/// </summary>
/// <param name="ExpiresAt">When the current access token runs out.</param>
[EventType]
public record ClaudeSubscriptionCredentialConfigured(DateTimeOffset ExpiresAt);
