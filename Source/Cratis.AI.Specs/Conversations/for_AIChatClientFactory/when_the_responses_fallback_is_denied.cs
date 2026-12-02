// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Cratis.AI.Providers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Conversations.for_AIChatClientFactory;

public class when_the_responses_fallback_is_denied : an_in_process_client
{
    Exception? _failure;
    int _calls;
    string? _path;

    async Task Because()
    {
        await using var server = Listen(async context =>
        {
            Interlocked.Increment(ref _calls);
            _path = context.Request.Path.Value;
            context.Response.Headers.Connection = "close";
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"error":{"message":"Please use /v1/responses","type":"invalid_request_error"}}""");
        });
        await server.StartAsync();
        var port = new Uri(server.Urls.Single()).Port;
        var origin = $"http://127.0.0.1:{port}";
        var resolutions = 0;
        await using var services = Services(origin, new(IPAddress.Loopback, port), () =>
            [Interlocked.Increment(ref resolutions) == 1 ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2")]);
        var factory = services.GetRequiredService<AIChatClientFactory>();
        using var client = factory.Create(AIProviderType.AzureOpenAI, "fixture-key", origin, "fixture-model")!.Value.Client;
        _failure = await Catch.Exception(() => client.GetResponseAsync([new(ChatRole.User, "Hello")]));
    }

    [Fact] void should_report_the_fallback_as_failed() => _failure.ShouldNotBeNull();
    [Fact] void should_check_the_destination_again_when_the_fallback_reconnects() => (Resolved.Count > 1).ShouldBeTrue();
    [Fact] void should_not_connect_to_the_denied_destination() => Connected.Select(endpoint => endpoint.Address).SequenceEqual([IPAddress.Loopback]).ShouldBeTrue();
    [Fact] void should_send_only_the_chat_completions_request() => (_calls == 1 && _path!.EndsWith("/chat/completions", StringComparison.Ordinal)).ShouldBeTrue();
}
