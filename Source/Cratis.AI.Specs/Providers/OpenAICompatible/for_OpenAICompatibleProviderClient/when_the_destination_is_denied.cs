// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Agents;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Providers.OpenAICompatible.for_OpenAICompatibleProviderClient;

public class when_the_destination_is_denied : an_in_process_client
{
    LanguageModelResult _refused = null!;
    LanguageModelResult _approved = null!;

    async Task Because()
    {
        await using var server = Listen(context => context.Response.WriteAsync("""{"choices":[{"message":{"content":"approved"}}]}"""));
        await server.StartAsync();
        var port = new Uri(server.Urls.Single()).Port;
        var permitted = false;
        var origin = $"http://127.0.0.1:{port}";
        await using var services = Services(origin, new(IPAddress.Loopback, port), () => [permitted ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2")]);
        var client = ActivatorUtilities.CreateInstance<OpenAICompatibleProviderClient>(services, Substitute.For<IAIProviderQuotaTracker>());
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, "fixture-key") { Endpoint = origin }.AsBound();
        _refused = await client.Complete("Hello", provider, "fixture-model", Effort.Low);
        permitted = true;
        _approved = await client.Complete("Hello", provider, "fixture-model", Effort.Low);
    }

    [Fact] void should_report_the_completion_as_failed() => _refused.Succeeded.ShouldBeFalse();
    [Fact] void should_connect_only_to_the_approved_destination() => Connected.Select(endpoint => endpoint.Address).SequenceEqual([IPAddress.Loopback]).ShouldBeTrue();
    [Fact] void should_complete_through_exact_approval() => _approved.Text.ShouldEqual("approved");
}
