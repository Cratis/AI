// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.Arc.Authorization;

namespace Cratis.AI.Providers.Adding;

/// <summary>
/// Command for adding an Anthropic AI provider - a named API key, callable from any agent that
/// picks it. Ported from Direct's <c>AIProviders.Adding.AddAnthropicProvider</c> (plan Section 5.2
/// step 4), rewired onto Chronicle's own [Encrypted] in place of Direct's
/// tenant-scoped <c>ISecurityTokenProtector</c>.
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="ApiKey">The Anthropic API key or Claude setup token - blank when the provider is to be signed in to a Claude subscription instead (<see cref="SigningIn.StartClaudeSubscriptionSignIn"/>).</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on it at once - zero for no limit.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record AddAnthropicProvider(AIProviderName Name, AIProviderApiKey ApiKey, MaxConcurrentJobs MaxConcurrentJobs)
{
    /// <summary>
    /// Handles the command by opening a new provider stream and appending an
    /// <see cref="AnthropicProviderAdded"/> event, with the API key protected at rest.
    /// </summary>
    /// <returns>A tuple of the provider identity (event source) and the event.</returns>
    public (AIProviderId, AnthropicProviderAdded) Handle() =>
        (AIProviderId.New(), new(Name, ApiKey, MaxConcurrentJobs));
}

/// <summary>
/// Represents the validator for the <see cref="AddAnthropicProvider"/> command.
/// </summary>
public class AddAnthropicProviderValidator : CommandValidator<AddAnthropicProvider>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddAnthropicProviderValidator"/> class.
    /// </summary>
    public AddAnthropicProviderValidator()
    {
        // The key may be left blank: the provider is then signed in to a Claude subscription from
        // its row, which is the way to use a subscription without minting a token by hand.
        RuleFor(_ => _.Name).NotEqual(AIProviderName.NotSet).WithMessage("A name is required");
    }
}

/// <summary>
/// Event raised when an Anthropic AI provider has been added.
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="ApiKey">The Anthropic API key, protected at rest.</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on the provider at once - zero for no limit.</param>
[EventType]
public record AnthropicProviderAdded(AIProviderName Name, AIProviderApiKey ApiKey, MaxConcurrentJobs MaxConcurrentJobs);
