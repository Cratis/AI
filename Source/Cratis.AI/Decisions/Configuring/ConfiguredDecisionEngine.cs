// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Providers;
using Cratis.Arc.Authorization;

namespace Cratis.AI.Decisions.Configuring;

/// <summary>
/// The decision engine as it has been configured - what decisions are resolved through.
/// </summary>
/// <param name="Id">The one identity the configuration is recorded under.</param>
/// <param name="Type">Which engine was chosen last.</param>
/// <remarks>
/// <para>
/// Passive and read by identity, like <see cref="Providers.ConfiguredAIProvider"/>: it carries the
/// API key, so it never lands in a queryable collection, and it is only ever needed one instance at
/// a time.
/// </para>
/// <para>
/// Choosing the built-in engine retains the old Jev settings for display but invalidates the key.
/// Switching back to Jev requires entering the key again.
/// </para>
/// </remarks>
[ReadModel]
[Authorize(Policy = AIManagementPolicy.Name)]
[Passive]
[FromEvent<BuiltInDecisionEngineSelected>]
[FromEvent<JevDecisionEngineSelected>]
public record ConfiguredDecisionEngine(
    DecisionEngineId Id,
    [SetValue<BuiltInDecisionEngineSelected>(DecisionEngineType.BuiltIn)]
    [SetValue<JevDecisionEngineSelected>(DecisionEngineType.Jev)]
    DecisionEngineType Type)
{
    /// <summary>
    /// Gets the Jev API key, protected at rest - <see cref="DecisionEngineApiKey.NotSet"/> until Jev has been configured.
    /// </summary>
    /// <remarks>
    /// A sentinel rather than <see langword="null"/>: a nullable property on a passive read model
    /// reads back null from the running kernel whatever the events say.
    /// </remarks>
    [SetFrom<JevDecisionEngineSelected>(nameof(JevDecisionEngineSelected.ApiKey))]
    public DecisionEngineApiKey ApiKey { get; init; } = DecisionEngineApiKey.NotSet;

    /// <summary>
    /// Gets the Jev model - <see cref="ModelName.NotSet"/> until Jev has been configured.
    /// </summary>
    [SetFrom<JevDecisionEngineSelected>(nameof(JevDecisionEngineSelected.Model))]
    public ModelName Model { get; init; } = ModelName.NotSet;

    /// <summary>
    /// Gets the base address Jev is reached on - <see cref="DecisionEngineEndpoint.NotSet"/> until Jev has been configured.
    /// </summary>
    [SetFrom<JevDecisionEngineSelected>(nameof(JevDecisionEngineSelected.Endpoint))]
    public DecisionEngineEndpoint Endpoint { get; init; } = DecisionEngineEndpoint.NotSet;

    /// <summary>
    /// Gets the origin approved for the current Jev credential revision, or an empty value when there is no proof.
    /// </summary>
    [SetFrom<JevCredentialBound>(nameof(JevCredentialBound.Origin))]
    [SetValue<JevDecisionEngineSelected>("")]
    [SetValue<BuiltInDecisionEngineSelected>("")]
    public string CredentialOrigin { get; init; } = string.Empty;
}
