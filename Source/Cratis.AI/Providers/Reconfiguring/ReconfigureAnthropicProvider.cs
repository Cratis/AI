// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.Arc.Authorization;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Providers.Reconfiguring;

/// <summary>
/// Command for changing an Anthropic provider's API key - a blank value keeps whatever is already
/// recorded, rather than clearing it. Ported from Direct's
/// <c>AIProviders.Reconfiguring.ReconfigureAnthropicProvider</c> (plan Section 5.2 step 4), rewired
/// onto Chronicle's own [Encrypted].
/// </summary>
/// <param name="Provider">The provider to reconfigure.</param>
/// <param name="ApiKey">The new API key. Leave blank to keep a credential already approved for the same destination.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record ReconfigureAnthropicProvider(AIProviderId Provider, AIProviderApiKey ApiKey)
{
    /// <summary>
    /// Handles the command by appending an <see cref="AnthropicProviderReconfigured"/> event.
    /// </summary>
    /// <param name="eventStore">Provides the authoritative provider stream and its passive read models.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <returns>The event, or a validation error when the provider is not configured.</returns>
    public async Task<Result<EventsWithConcurrencyScopes, ValidationResult>> Handle(
        IEventStore eventStore, IServiceProvider services)
    {
        var (scope, current) = await CredentialBinding.Read(Provider, eventStore.EventLog, eventStore.ReadModels);
        if (current is null)
        {
            return ValidationResult.Error("The provider is not configured");
        }

        if (current.Type != AIProviderType.Anthropic)
        {
            return ValidationResult.Error("The provider has a different type");
        }

        return CredentialBinding.Set(Provider, current.Type, AIProviderEndpoint.NotSet, ApiKey, current, scope, services, key =>
            [new AnthropicProviderReconfigured(key)]);
    }
}

/// <summary>
/// Event raised when an Anthropic provider's API key has been changed.
/// </summary>
/// <param name="ApiKey">The new API key, protected at rest.</param>
[EventType]
public record AnthropicProviderReconfigured(AIProviderApiKey ApiKey);
