// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Configuration.Seeding.given;
using Cratis.AI.Providers;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.Seeding.for_StartupSeedCommandPipeline;

public class when_executing_through_the_real_pipeline : a_startup_seed_pipeline<AddSeededOpenAIProvider>
{
    readonly AddSeededOpenAIProvider _command = new(AIProviderId.NotSet, AIProviderName.NotSet, AIProviderApiKey.NotSet);
    CommandResult _fromStartup;
    CommandResult _fromDefault;

    async Task Because()
    {
        _fromStartup = await Execute(_command, StartupPipeline);
        _fromDefault = await Execute(_command, _services.GetRequiredService<ICommandPipeline>());
    }

    [Fact] void should_apply_validation_in_the_startup_pipeline() => _fromStartup.IsValid.ShouldBeFalse();

    [Fact] void should_resolve_the_seed_handler_in_the_startup_pipeline() => _fromStartup.ExceptionMessages.ShouldBeEmpty();

    [Fact] void should_not_resolve_the_seed_handler_in_the_default_pipeline() =>
        _fromDefault.ExceptionMessages.ShouldEqual(CommandResult.MissingHandler(_fromDefault.CorrelationId, _command.GetType()).ExceptionMessages);
}
