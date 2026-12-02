// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;
using Cratis.Arc.Authorization;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Providers.Refreshing;

/// <summary>
/// Command for recording that a ChatGPT subscription credential has been rotated.
/// <para>
/// This is not a person reconfiguring a provider, which is why it is its own command and its own
/// event rather than reusing <c>ReconfigureOpenAIProvider</c>: it is the system keeping a credential
/// that rotates on every use current, and the log should read that way. It also has no
/// blank-keeps-existing behavior - a refresh either produced a new credential or it did not happen.
/// </para>
/// <para>
/// Recording it is not optional bookkeeping. OpenAI retires a refresh token the moment it is spent,
/// so the credential Direct holds after an exchange is the <b>only</b> live one; failing to store
/// it back would leave the provider authenticating with a token the vendor has already discarded,
/// which fails on the next dispatch with nothing to point at.
/// </para>
/// </summary>
/// <param name="Provider">The provider whose credential was rotated.</param>
/// <param name="Credential">The freshly minted credential, unprotected - protected here before it lands on the event.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record RecordRefreshedOpenAISubscription(AIProviderId Provider, AIProviderApiKey Credential)
{
    /// <summary>
    /// Handles the command by appending an <see cref="OpenAISubscriptionCredentialRefreshed"/> event.
    /// </summary>
    /// <param name="eventStore">Provides the authoritative provider stream and its passive read models.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <returns>The events, or a validation error when the provider or credential is not valid.</returns>
    /// <remarks>
    /// The rotation also restates when the credential now expires, so the operator-facing listing
    /// tracks the live one rather than the expiry of whatever was originally pasted in.
    /// </remarks>
    public async Task<Result<EventsWithConcurrencyScopes, ValidationResult>> Handle(
        IEventStore eventStore, IServiceProvider services)
    {
        var (scope, current) = await CredentialBinding.Read(Provider, eventStore.EventLog, eventStore.ReadModels);
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type is not (AIProviderType.OpenAI or AIProviderType.OpenAICodex) ||
            !OpenAICredential.IsUsableSubscriptionCredential(Credential))
        {
            return ValidationResult.Error("A ChatGPT subscription credential and compatible provider are required");
        }

        return CredentialBinding.Set(Provider, current.Type, AIProviderEndpoint.NotSet, Credential, current, scope, services, key =>
            [new OpenAISubscriptionCredentialRefreshed(key), OpenAICredentialKind.EventFor(key)]);
    }
}

/// <summary>
/// Event raised when a ChatGPT subscription credential has been exchanged for a fresh one, retiring
/// the refresh token it was minted from.
/// </summary>
/// <param name="ApiKey">The refreshed credential, protected at rest.</param>
[EventType]
public record OpenAISubscriptionCredentialRefreshed(AIProviderApiKey ApiKey);
