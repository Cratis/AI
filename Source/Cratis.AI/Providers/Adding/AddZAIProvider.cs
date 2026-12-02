// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.Arc.Authorization;
using Cratis.Chronicle.EventSequences;
using Cratis.Monads;

namespace Cratis.AI.Providers.Adding;

/// <summary>
/// Command for adding a Z.ai AI provider - a GLM account reached through Z.ai's Anthropic-compatible
/// API at a configurable endpoint. Ported from Direct's <c>AIProviders.Adding.AddZAIProvider</c>
/// (plan Section 5.2 step 4).
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="Endpoint">The Z.ai endpoint - the base URL the Anthropic-compatible API sits under.</param>
/// <param name="ApiKey">The Z.ai API key.</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on it at once - zero for no limit.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record AddZAIProvider(AIProviderName Name, AIProviderEndpoint Endpoint, AIProviderApiKey ApiKey, MaxConcurrentJobs MaxConcurrentJobs)
{
    /// <summary>
    /// Handles the command by opening a new provider stream and appending a
    /// <see cref="ZAIProviderAdded"/> event, with the API key protected at rest.
    /// </summary>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <returns>A tuple of the provider identity (event source) and the event.</returns>
    public Result<(AIProviderId, EventsWithConcurrencyScopes), ValidationResult> Handle(IServiceProvider services) =>
        CredentialBinding.Add(AIProviderType.ZAI, Endpoint, ApiKey, services, key => [new ZAIProviderAdded(Name, Endpoint, key, MaxConcurrentJobs)]);
}

/// <summary>
/// Represents the validator for the <see cref="AddZAIProvider"/> command.
/// </summary>
public class AddZAIProviderValidator : CommandValidator<AddZAIProvider>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddZAIProviderValidator"/> class.
    /// </summary>
    public AddZAIProviderValidator()
    {
        RuleFor(_ => _.Name).NotEqual(AIProviderName.NotSet).WithMessage("A name is required");
        RuleFor(_ => _.Endpoint).NotEqual(AIProviderEndpoint.NotSet).WithMessage("An endpoint is required");
        RuleFor(_ => _.ApiKey).NotEqual(AIProviderApiKey.NotSet).WithMessage("An API key is required");
    }
}

/// <summary>
/// Event raised when a Z.ai AI provider has been added.
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="Endpoint">The Z.ai endpoint - the base URL the Anthropic-compatible API sits under.</param>
/// <param name="ApiKey">The Z.ai API key, protected at rest.</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on the provider at once - zero for no limit.</param>
[EventType]
public record ZAIProviderAdded(AIProviderName Name, AIProviderEndpoint Endpoint, AIProviderApiKey ApiKey, MaxConcurrentJobs MaxConcurrentJobs);
