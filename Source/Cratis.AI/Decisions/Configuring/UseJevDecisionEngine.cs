// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Decisions.Jev;
using Cratis.AI.Providers;
using Cratis.Arc.Authorization;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Decisions.Configuring;

/// <summary>
/// Command for making decisions through TypeSafe AI's Jev.
/// </summary>
/// <param name="ApiKey">The TypeSafe API key. Leave blank only to keep the active Jev credential at the same origin.</param>
/// <param name="Model">The Jev model - blank means <c>jev-latest</c>.</param>
/// <param name="Endpoint">The base address - blank means TypeSafe AI's own API.</param>
/// <remarks>
/// Choosing Jev replaces whatever engine was in force: there is only ever one decision engine, so
/// this is a selection, not an addition to a list.
/// </remarks>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record UseJevDecisionEngine(
    DecisionEngineApiKey ApiKey,
    ModelName Model,
    DecisionEngineEndpoint Endpoint) : ICanProvideEventSourceId
{
    /// <summary>
    /// Gets the one identity the decision engine configuration is recorded under.
    /// </summary>
    /// <returns>The event source id.</returns>
    public EventSourceId GetEventSourceId() => DecisionEngineId.Default;

    /// <summary>
    /// Handles the command by appending a <see cref="JevDecisionEngineSelected"/> event, with the API
    /// key protected at rest.
    /// </summary>
    /// <param name="eventStore">Provides the authoritative decision configuration stream and its passive read model.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <returns>The events, or a validation error when the credential cannot be bound.</returns>
    public async Task<Result<EventsWithConcurrencyScopes, ValidationResult>> Handle(
        IEventStore eventStore, IServiceProvider services)
    {
        var id = GetEventSourceId();
        var scope = await CredentialBinding.Capture(id, eventStore.EventLog);
        var current = await eventStore.ReadModels.GetInstanceById<ConfiguredDecisionEngine>(id);
        var endpoint = IsBlank(Endpoint?.Value) ? JevDefaults.Endpoint : Endpoint!;
        var model = IsBlank(Model?.Value) ? JevDefaults.Model : Model!;
        var apiKey = IsBlank(ApiKey?.Value) && current is { Type: DecisionEngineType.Jev } && JevCredentialBinding.Matches(current.CredentialOrigin, endpoint)
            ? current.ApiKey
            : ApiKey;
        if (IsBlank(apiKey?.Value))
        {
            return ValidationResult.Error("An API key is required");
        }

        if (!Uri.TryCreate(endpoint.Value, UriKind.Absolute, out _))
        {
            return ValidationResult.Error("The endpoint must be an absolute address");
        }

        if (!CredentialBinding.TryApprove(endpoint.Value, services, out var origin))
        {
            return ValidationResult.Error("The decision engine destination is not approved");
        }

        return CredentialBinding.Batch(id, scope, [new JevDecisionEngineSelected(apiKey!, model, endpoint), new JevCredentialBound(origin)]);
    }

    static bool IsBlank(string? value) => string.IsNullOrWhiteSpace(value);
}

/// <summary>
/// Event raised when TypeSafe AI's Jev has been chosen to make decisions through.
/// </summary>
/// <param name="ApiKey">The TypeSafe API key, protected at rest.</param>
/// <param name="Model">The Jev model.</param>
/// <param name="Endpoint">The base address Jev is reached on.</param>
[EventType]
public record JevDecisionEngineSelected(DecisionEngineApiKey ApiKey, ModelName Model, DecisionEngineEndpoint Endpoint);
