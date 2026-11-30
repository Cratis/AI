// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;
using Microsoft.Extensions.Primitives;

namespace Cratis.AI.ReverseProxy.Routing;

/// <summary>An endpoint and protocol selected for a request.</summary>
/// <param name="Endpoint">The selected endpoint snapshot.</param>
/// <param name="Protocol">The protocol selected for the request.</param>
/// <param name="Generation">The registry token at selection time.</param>
internal sealed record ModelSelection(ModelEndpoint Endpoint, AIProtocol Protocol, IChangeToken Generation)
{
    /// <summary>Gets the outbound request option carrying the selection.</summary>
    public static HttpRequestOptionsKey<ModelSelection> RequestOption { get; } = new("Cratis.AI.ReverseProxy.ModelSelection");

    /// <summary>Checks whether the selection still belongs to the current endpoint generation.</summary>
    /// <param name="endpoints">The endpoint registry.</param>
    /// <returns>Whether the selection is current.</returns>
    public bool IsCurrent(IModelEndpoints endpoints) =>
        endpoints is ModelEndpoints registry ? registry.IsCurrent(Generation) : !Generation.HasChanged;
}
