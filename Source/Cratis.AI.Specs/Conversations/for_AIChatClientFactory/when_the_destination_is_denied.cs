// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Cratis.AI.Providers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Conversations.for_AIChatClientFactory;

public class when_the_destination_is_denied : an_in_process_client
{
    Exception? _failure;
    ChatResponse _approved = null!;

    async Task Because()
    {
        await using var server = Listen(async context =>
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"id":"fixture","object":"chat.completion","created":0,"model":"fixture-model","choices":[{"index":0,"message":{"role":"assistant","content":"approved"},"finish_reason":"stop"}]}""");
        });
        await server.StartAsync();
        var port = new Uri(server.Urls.Single()).Port;
        var origin = $"http://127.0.0.1:{port}";
        var permitted = false;
        await using var services = Services(origin, new(IPAddress.Loopback, port), () => [permitted ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2")]);
        var factory = services.GetRequiredService<AIChatClientFactory>();
        using var client = factory.Create(AIProviderType.OpenAICompatible, null, origin, "fixture-model")!.Value.Client;
        ChatMessage[] messages = [new(ChatRole.User, "Hello")];
        _failure = await Catch.Exception(() => client.GetResponseAsync(messages));
        permitted = true;
        _approved = await client.GetResponseAsync(messages);
    }

    [Fact] void should_report_that_the_sdk_could_not_complete_the_request() => _failure.ShouldNotBeNull();
    [Fact] void should_connect_only_to_the_approved_destination() => Connected.Select(endpoint => endpoint.Address).SequenceEqual([IPAddress.Loopback]).ShouldBeTrue();
    [Fact] void should_complete_through_exact_approval() => _approved.Text.ShouldEqual("approved");
}
