// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Cratis.AI.Egress;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

public class an_outbound_host : Specification
{
    protected static readonly IPAddress PublicAddress = IPAddress.Parse("93.184.216.34");
    readonly ConcurrentQueue<string> _resolved = new();
    readonly ConcurrentQueue<IPEndPoint> _connected = new();

    protected IReadOnlyCollection<string> Resolved => _resolved;
    protected IReadOnlyCollection<IPEndPoint> Connected => _connected;

    protected static IConfigurationRoot ConfigurationFor(string origin, params string[] pins) => new ConfigurationBuilder()
        .AddInMemoryCollection(PolicyEntries(origin, pins))
        .Build();

    protected static Dictionary<string, string?> PolicyEntries(string origin, params string[] pins)
    {
        const string entry = "Cratis:AI:Egress:AllowedOrigins:0";
        var entries = new Dictionary<string, string?> { [$"{entry}:Origin"] = origin };
        for (var i = 0; i < pins.Length; i++)
        {
            entries[$"{entry}:Destinations:{i}"] = pins[i];
        }

        return entries;
    }

    protected static async ValueTask<Stream> ConnectLocally(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        var client = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await client.ConnectAsync(endpoint, cancellationToken);
            return new NetworkStream(client, ownsSocket: true);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    protected DelegatingHandler Handler(
        IConfiguration configuration,
        Func<CancellationToken, Task<IPAddress[]>> resolve,
        Func<IPEndPoint, CancellationToken, ValueTask<Stream>>? connect = null)
    {
        var policy = new OutboundOptions(OutboundOptions.ReadSection(configuration).GetSection("AllowedOrigins"));
        var connections = new OutboundConnections(
            policy,
            (host, cancellationToken) =>
            {
                _resolved.Enqueue(host);
                return resolve(cancellationToken);
            },
            (endpoint, cancellationToken) =>
            {
                _connected.Enqueue(endpoint);
                return connect is null ? throw new InvalidOperationException("Unexpected connect in a denial spec") : connect(endpoint, cancellationToken);
            });
        return OutboundHttpRegistration.CreateHandler(policy, connections);
    }
}
