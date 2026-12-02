// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration.given;

public class an_in_process_client : an_outbound_host
{
    protected static WebApplication Listen(RequestDelegate respond)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(respond);
        return app;
    }

    protected ServiceProvider Services(string origin, IPEndPoint listener, Func<IPAddress[]> answers) => new ServiceCollection()
        .AddLogging()
        .AddCratisAI(_ => { })
        .AddSingleton<Providers.Anthropic.IClaudeCodeStreamingProcess>(_ => Substitute.For<Providers.Anthropic.IClaudeCodeStreamingProcess>())
        .AddKeyedSingleton<HttpMessageHandler>(OutboundHttpRegistration.Name, (_, _) => Handler(
            ConfigurationFor(origin, "127.0.0.1"),
            _ => Task.FromResult(answers()),
            (_, cancellationToken) => ConnectLocally(listener, cancellationToken)))
        .BuildServiceProvider();
}
