// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.Arc.Authorization;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Providers.Reconfiguring;

/// <summary>
/// Command for changing an OpenAI-compatible provider's endpoint and/or API key - a blank API key
/// keeps an approved credential at the same origin. Ported from Direct's
/// <c>AIProviders.Reconfiguring.ReconfigureOpenAICompatibleProvider</c> (plan Section 5.2 step 4).
/// </summary>
/// <param name="Provider">The provider to reconfigure.</param>
/// <param name="Endpoint">The new endpoint.</param>
/// <param name="ApiKey">The new API key. Leave blank to keep a credential already approved for the same destination.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record ReconfigureOpenAICompatibleProvider(AIProviderId Provider, AIProviderEndpoint Endpoint, AIProviderApiKey ApiKey)
{
    /// <summary>
    /// Handles the command by appending an <see cref="OpenAICompatibleProviderReconfigured"/> event.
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

        if (current.Type != AIProviderType.OpenAICompatible)
        {
            return ValidationResult.Error("The provider has a different type");
        }

        return CredentialBinding.Set(Provider, current.Type, Endpoint, ApiKey, current, scope, services, key =>
            [new OpenAICompatibleProviderReconfigured(Endpoint, key)]);
    }
}

/// <summary>
/// Represents the validator for the <see cref="ReconfigureOpenAICompatibleProvider"/> command.
/// </summary>
public class ReconfigureOpenAICompatibleProviderValidator : CommandValidator<ReconfigureOpenAICompatibleProvider>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReconfigureOpenAICompatibleProviderValidator"/> class.
    /// </summary>
    public ReconfigureOpenAICompatibleProviderValidator() =>
        RuleFor(_ => _.Endpoint).NotEqual(AIProviderEndpoint.NotSet).WithMessage("An endpoint is required");
}

/// <summary>
/// Event raised when an OpenAI-compatible provider's endpoint and/or API key has been changed.
/// </summary>
/// <param name="Endpoint">The new endpoint.</param>
/// <param name="ApiKey">The new API key, protected at rest.</param>
[EventType]
public record OpenAICompatibleProviderReconfigured(AIProviderEndpoint Endpoint, AIProviderApiKey ApiKey);
