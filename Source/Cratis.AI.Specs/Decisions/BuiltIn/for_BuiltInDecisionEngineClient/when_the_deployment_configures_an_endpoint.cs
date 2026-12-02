// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Decisions.BuiltIn.for_BuiltInDecisionEngineClient;

public class when_the_deployment_configures_an_endpoint : Specification
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_require_a_separate_egress_entry_to_start(bool allowed)
    {
        const string endpoint = "http://decision-engine.invalid:8080";
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration[$"{BuiltInDecisionEngineOptions.SectionName}:Endpoint"] = endpoint;
        if (allowed)
        {
            builder.Configuration["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = endpoint;
            builder.Configuration["Cratis:AI:Egress:AllowedOrigins:0:Destinations:0"] = "127.0.0.1";
        }

        builder.Services.AddCratisAI(ai => ai.WithDecisions());
        using var host = builder.Build();
        var cancellationToken = TestContext.Current.CancellationToken;
        var failure = await Catch.Exception(() => host.StartAsync(cancellationToken));
        if (allowed)
        {
            failure.ShouldBeNull();
            await host.StopAsync(cancellationToken);
        }
        else
        {
            failure.ShouldBeOfExactType<OptionsValidationException>();
        }
    }
}
