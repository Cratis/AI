// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Authorization;

namespace Cratis.AI.Providers.Adding;

/// <summary>
/// Command for adding an Anthropic provider that runs on a Claude subscription. It carries no key:
/// the credential arrives afterwards from the sign-in (<see cref="SigningIn.StartClaudeSubscriptionSignIn"/>),
/// the same way a Copilot or Codex provider is added first and connected second. A key typed in
/// instead is a different fact and a different command, <see cref="AddAnthropicProvider"/>.
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on it at once - zero for no limit.</param>
[Command]
[Authorize(Policy = AIManagementPolicy.Name)]
public record AddClaudeSubscriptionProvider(AIProviderName Name, MaxConcurrentJobs MaxConcurrentJobs)
{
    /// <summary>
    /// Handles the command by opening a new provider stream and appending a
    /// <see cref="ClaudeSubscriptionProviderAdded"/> event. No credential is fabricated: no worker
    /// can dispatch through the provider until the sign-in has produced one.
    /// </summary>
    /// <returns>A tuple of the provider identity (event source) and the event.</returns>
    public (AIProviderId, ClaudeSubscriptionProviderAdded) Handle() =>
        (AIProviderId.New(), new(Name, MaxConcurrentJobs));
}

/// <summary>
/// Represents the validator for the <see cref="AddClaudeSubscriptionProvider"/> command.
/// </summary>
public class AddClaudeSubscriptionProviderValidator : CommandValidator<AddClaudeSubscriptionProvider>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddClaudeSubscriptionProviderValidator"/> class.
    /// </summary>
    public AddClaudeSubscriptionProviderValidator() =>
        RuleFor(_ => _.Name).NotEqual(AIProviderName.NotSet).WithMessage("A name is required");
}

/// <summary>
/// Event raised when an Anthropic provider has been added to be signed in to a Claude subscription.
/// </summary>
/// <param name="Name">The provider's display name.</param>
/// <param name="MaxConcurrentJobs">How many worker sessions may run on the provider at once - zero for no limit.</param>
[EventType]
public record ClaudeSubscriptionProviderAdded(AIProviderName Name, MaxConcurrentJobs MaxConcurrentJobs);
