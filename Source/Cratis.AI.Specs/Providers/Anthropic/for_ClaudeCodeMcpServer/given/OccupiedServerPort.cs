// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Net;
using System.Net.Sockets;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeCodeMcpServer.given;

/// <summary>
/// Creates a server that has not started, together with a listener that holds the port it reserved.
/// </summary>
/// <remarks>
/// The server does not hold its reserved port until it starts, so another process or spec can take the port
/// before the listener binds it. A lost race is a failed setup, not an outcome, so it is repeated with a new server.
/// </remarks>
public static class OccupiedServerPort
{
    const int MaxAttempts = 10;

    /// <summary>
    /// Creates the server and the listener on its reserved port.
    /// </summary>
    /// <param name="listen">Starts a listener on the given endpoint, releasing it if it cannot start.</param>
    /// <typeparam name="TListener">Type of listener.</typeparam>
    /// <returns>The server and the listener that holds its port.</returns>
    public static async Task<(ClaudeCodeMcpServer Server, TListener Listener)> Create<TListener>(Func<Uri, TListener> listen)
    {
        for (var attempt = 1; ; attempt++)
        {
            var server = new ClaudeCodeMcpServer([]);
            try
            {
                return (server, listen(server.Endpoint));
            }
            catch (Win32Exception) when (attempt < MaxAttempts)
            {
                // SocketException and HttpListenerException both derive from Win32Exception.
                await server.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Creates the server and a TCP listener on its reserved port.
    /// </summary>
    /// <returns>The server and the TCP listener that holds its port.</returns>
    public static Task<(ClaudeCodeMcpServer Server, TcpListener Listener)> CreateWithTcpListener() => Create(endpoint =>
    {
        var listener = new TcpListener(IPAddress.Loopback, endpoint.Port);
        try
        {
            listener.Start();
            return listener;
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    });
}
