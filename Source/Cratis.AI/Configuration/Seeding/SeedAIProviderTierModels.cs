// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Providers.Configuring;
using Cratis.AI.Providers.Removing;
using Cratis.AI.Providers.SettingTierModels;
using Cratis.Arc.Authorization;
using Cratis.Monads;

namespace Cratis.AI.Configuration.Seeding;

/// <summary>
/// Command run only through <see cref="AISeeder"/> to give a seeded provider its tier models, only while it has none.
/// </summary>
/// <remarks>
/// <see cref="SetAIProviderTierModels"/> replaces the whole table, which is right for an administrator
/// and wrong for a seed that runs on every start: it would put back what an administrator changed. This
/// one decides on whether the table was <em>ever</em> set (a passive read model over the provider's own
/// stream, so it cannot be behind), not on its current value: an administrator who sets every tier to
/// <c>NotSet</c> to restore the vendor defaults has made a choice the next start must keep. A run that
/// stopped after creating the provider can still finish the job later, because nothing was set yet.
/// </remarks>
/// <param name="Provider">The provider to set the models on.</param>
/// <param name="Models">The models to set.</param>
// In-process seeding command: intentionally not [Command] so Arc never maps it to HTTP or proxies (#1384).
#pragma warning disable ARC0002
[Authorize(Policy = AIManagementPolicy.Name)]
public record SeedAIProviderTierModels(AIProviderId Provider, TierModels Models)
{
    /// <summary>
    /// Handles the command by appending an <see cref="AIProviderTierModelsSet"/> event when the provider has no tier models yet.
    /// </summary>
    /// <param name="history">Whether the tier models were ever set - <see langword="null"/> when they never were.</param>
    /// <returns>The events - none when the tier models were ever set.</returns>
    public Result<IEnumerable<object>, ValidationResult> Handle(SeededTierModelsHistory? history)
    {
        if (!StartupSeedingScope.IsActive)
        {
            return ValidationResult.Error("This command can only run during startup seeding");
        }

        if (history is not null)
        {
            return Result<IEnumerable<object>, ValidationResult>.Success([]);
        }

        return Result<IEnumerable<object>, ValidationResult>.Success([new AIProviderTierModelsSet(Models)]);
    }
}
#pragma warning restore ARC0002

/// <summary>
/// Records that a provider's tier models were set at least once, whatever they were set to - read from
/// the provider's own stream, so it cannot be behind the way a list read model can. It ends when the
/// provider is removed, like <see cref="ConfiguredAIProvider"/>, so a provider seeded again after a
/// removal gets its tier models again.
/// </summary>
/// <param name="Id">The provider's identity.</param>
/// <param name="Models">The tier models last set - the projection needs a mapped value to hold an instance at all.</param>
[ReadModel]
[Authorize(Policy = AIManagementPolicy.Name)]
[Passive]
[FromEvent<AIProviderTierModelsSet>]
[RemovedWith<AIProviderRemoved>]
[RemovedWith<AIModelRemoved>]
public record SeededTierModelsHistory(AIProviderId Id, TierModels Models);

/// <summary>
/// Represents the validator for the <see cref="SeedAIProviderTierModels"/> command.
/// </summary>
public class SeedAIProviderTierModelsValidator : CommandValidator<SeedAIProviderTierModels>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SeedAIProviderTierModelsValidator"/> class.
    /// </summary>
    public SeedAIProviderTierModelsValidator()
    {
        RuleFor(_ => _.Provider).NotEqual(AIProviderId.NotSet).WithMessage("A provider is required");
    }
}
