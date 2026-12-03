// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.Seeding.for_AddSeededOpenAIProvider.when_handling;

public class and_the_provider_does_not_exist : Specification
{
    const string SeedKey = "synthetic-seed-key";

    ConfiguredAIProvider _provider;

    async Task Because()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = "https://api.openai.com"
            })
            .Build();
        var command = new ManagementCommandScenario<AddSeededOpenAIProvider>();
        command.Services.AddSingleton<IConfiguration>(configuration);
        OutboundHttpRegistration.Add(command.Services);
        var id = AIProviderId.New();
        using var scope = StartupSeedingScope.Begin();
        await command.Execute(new AddSeededOpenAIProvider(id, "OpenAI", SeedKey));

        var projection = new ReadModelScenario<ConfiguredAIProvider>();
        await projection.Given.ForEventSource(id).Events(command.AppendedEvents
            .Where(entry => entry.Event.Context.EventSourceId == (EventSourceId)id)
            .Select(entry => entry.Event.Content).ToArray());
        _provider = projection.Instance!;
    }

    [Fact] void should_expose_the_approved_key_to_the_provider_client() => _provider.ApiKey.Value.ShouldEqual(SeedKey);
}
