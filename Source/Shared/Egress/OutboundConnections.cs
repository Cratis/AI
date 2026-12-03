// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;

namespace Cratis.AI.Egress;

/// <summary>Validates each DNS answer before opening numeric TCP connections for the HTTP handler.</summary>
/// <param name="options">The immutable host policy.</param>
/// <param name="resolve">The resolver used once per connection.</param>
/// <param name="connect">The numeric endpoint connector.</param>
internal sealed class OutboundConnections(
    OutboundOptions options,
    Func<string, CancellationToken, Task<IPAddress[]>> resolve,
    Func<IPEndPoint, CancellationToken, ValueTask<Stream>> connect)
{
    /// <summary>Uses the system resolver and a direct TCP connector.</summary>
    /// <param name="options">The immutable host policy.</param>
    /// <returns>The connection opener.</returns>
    internal static OutboundConnections Create(OutboundOptions options) => new(options, Resolve, Connect);

    /// <summary>Opens a connection only after checking the origin and every resolved destination.</summary>
    /// <param name="context">The handler's connection context.</param>
    /// <param name="cancellationToken">Cancels resolution and connection attempts.</param>
    /// <returns>The stream passed back to the HTTP handler for TLS and HTTP.</returns>
    /// <exception cref="HttpRequestException">The origin or a resolved destination is refused.</exception>
    internal async ValueTask<Stream> Open(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        if (!options.TryGetDestinations(context.InitialRequestMessage.RequestUri, out var origin, out var pins) || context.DnsEndPoint.Port != origin.Port)
        {
            throw new HttpRequestException("AI egress origin is not allowed.");
        }

        var answers = await resolve(origin.Host, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var addresses = answers.Select(OutboundDestinations.Canonicalize).Distinct().ToArray();
        if (HasInvalidAddress(answers, addresses, pins))
        {
            throw new HttpRequestException("AI egress destination is not allowed.");
        }

        return await ConnectApproved(addresses, origin.Port, cancellationToken).ConfigureAwait(false);
    }

    static bool HasInvalidAddress(IPAddress[] answers, IPAddress[] addresses, IReadOnlyList<IPNetwork> pins) =>
        addresses.Length == 0 || answers.Any(OutboundDestinations.HasScope) || addresses.Any(address => !OutboundDestinations.IsAllowed(address, pins));

    static Task<IPAddress[]> Resolve(string host, CancellationToken cancellationToken) =>
        IPAddress.TryParse(host, out var literal)
            ? Task.FromResult<IPAddress[]>([literal])
            : Dns.GetHostAddressesAsync(host, cancellationToken);

    static async ValueTask<Stream> Connect(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        Socket? pending = null;
        try
        {
            pending = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            await pending.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
            pending.NoDelay = true;
            var stream = new NetworkStream(pending, ownsSocket: true);
            pending = null;
            return stream;
        }
        finally
        {
            pending?.Dispose();
        }
    }

    async ValueTask<Stream> ConnectApproved(IPAddress[] addresses, int port, CancellationToken cancellationToken)
    {
        for (var i = 0; i < addresses.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await connect(new IPEndPoint(addresses[i], port), cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException) when (i < addresses.Length - 1 && !cancellationToken.IsCancellationRequested)
            {
                // Retry only addresses from the same fully checked DNS answer.
            }
        }

        throw new HttpRequestException("AI egress could not establish a connection.");
    }
}
