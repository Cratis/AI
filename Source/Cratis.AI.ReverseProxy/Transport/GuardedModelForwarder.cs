// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Yarp.ReverseProxy.Forwarder;

namespace Cratis.AI.ReverseProxy.Transport;

/// <summary>Preserves YARP's streaming handoff while checking the selected backend origin.</summary>
internal sealed class GuardedModelForwarder : IForwarderHttpClientFactory, IDisposable
{
    readonly ModelTransportHandler _handler;
    readonly HttpMessageInvoker _invoker;

    /// <summary>Initializes the guarded forwarder.</summary>
    /// <param name="endpoints">The backend registry.</param>
    /// <param name="transport">The checked or attested transport.</param>
    /// <param name="isAllowed">The backend origin preflight.</param>
    internal GuardedModelForwarder(IModelEndpoints endpoints, IModelTransport transport, Func<Uri, bool> isAllowed)
    {
        _handler = new ModelTransportHandler(endpoints, transport) { IsAllowed = isAllowed };
        _invoker = new HttpMessageInvoker(_handler, disposeHandler: false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _invoker.Dispose();
        _handler.Dispose();
    }

    /// <inheritdoc/>
    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => _invoker;
}
