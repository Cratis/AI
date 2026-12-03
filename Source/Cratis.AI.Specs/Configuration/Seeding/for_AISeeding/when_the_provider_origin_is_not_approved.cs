// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.Seeding.for_AISeeding;

public class when_the_provider_origin_is_not_approved : Specification
{
    readonly ManagementCommandScenario<AddSeededOpenAIProvider> _scenario = new();
    readonly ICommandPipeline _pipeline = Substitute.For<ICommandPipeline>();
    readonly ILogger<AISeeding> _logger = Substitute.For<ILogger<AISeeding>>();
    SeedOutcome _outcome;
    CommandResult _result;

    async Task Because()
    {
        OutboundHttpRegistration.Add(_scenario.Services);
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        _pipeline.Execute(Arg.Any<AddSeededOpenAIProvider>()).Returns(async call =>
        {
            _result = await _scenario.Execute(call.Arg<AddSeededOpenAIProvider>());
            return _result;
        });
        var seed = new SeededOpenAIProvider("OpenAI", "synthetic-seed-key", [], TierModels.NotSet);
        using var scope = StartupSeedingScope.Begin();
        _outcome = await new AISeeding(_pipeline, _logger).Apply(seed);
    }

    [Fact] void should_refuse_the_provider_with_a_validation_error() => _result.ValidationResults.Count().ShouldEqual(1);
    [Fact] void should_not_write_a_provider_or_credential() => _scenario.AppendedEvents.ShouldBeEmpty();
    [Fact] void should_report_a_failed_seed() => _outcome.ShouldEqual(SeedOutcome.Failed);
    [Fact] void should_warn_about_the_failure() => _logger.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(ILogger.Log) &&
        Equals(call.GetArguments()[0], LogLevel.Warning)).ShouldBeTrue();
}
