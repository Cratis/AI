// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.AI.ReverseProxy.Protocols;
using Microsoft.Extensions.Primitives;

namespace Cratis.AI.ReverseProxy.Endpoints;

/// <summary>
/// An in-memory <see cref="IModelEndpoints"/>. Reads take a snapshot and never block a change.
/// </summary>
public sealed class ModelEndpoints : IModelEndpoints, IDisposable
{
    readonly Lock _lock = new();
    ImmutableSortedDictionary<string, ModelEndpoint> _endpoints = ImmutableSortedDictionary.Create<string, ModelEndpoint>(StringComparer.Ordinal);
    Generation _generation = new();

    /// <inheritdoc/>
    public IReadOnlyList<ModelEndpoint> All => [.. _endpoints.Values];

    static void Validate(ModelEndpoint endpoint)
    {
        if (!ModelEndpoint.IsValidId(endpoint.Id))
        {
            throw new ArgumentException($"'{endpoint.Id}' is not a valid endpoint identity: use 1 to 63 lowercase letters, digits or hyphens", nameof(endpoint));
        }
    }

    static bool Same(ImmutableSortedDictionary<string, ModelEndpoint> left, ImmutableSortedDictionary<string, ModelEndpoint> right) =>
        left.Count == right.Count &&
        left.All(pair => right.TryGetValue(pair.Key, out var other) && Equivalent(pair.Value, other));

    static bool Equivalent(ModelEndpoint left, ModelEndpoint right) =>
        left.Name == right.Name && left.BaseUrl == right.BaseUrl && left.Protocols == right.Protocols && left.ApiKey == right.ApiKey &&
        left.Models.SequenceEqual(right.Models);

    /// <inheritdoc/>
    public void Dispose() => _generation.Source.Dispose();

    /// <inheritdoc/>
    public IChangeToken GetChangeToken()
    {
        lock (_lock)
        {
            return _generation.Token;
        }
    }

    /// <inheritdoc/>
    public ModelEndpoint? Find(string id) => _endpoints.GetValueOrDefault(id);

    /// <inheritdoc/>
    public ModelEndpoint? FindForModel(string model, AIProtocol protocol) =>
        _endpoints.Values.FirstOrDefault(endpoint => endpoint.Protocols.HasFlag(protocol) && endpoint.Serves(model));

    /// <inheritdoc/>
    public void Set(ModelEndpoint endpoint)
    {
        Validate(endpoint);
        Change(endpoints => endpoints.SetItem(endpoint.Id, endpoint));
    }

    /// <inheritdoc/>
    public bool Remove(string id)
    {
        var removed = false;
        Change(endpoints =>
        {
            removed = endpoints.ContainsKey(id);
            return endpoints.Remove(id);
        });
        return removed;
    }

    /// <inheritdoc/>
    public void ReplaceAll(IEnumerable<ModelEndpoint> endpoints)
    {
        var next = endpoints.ToArray();
        foreach (var endpoint in next)
        {
            Validate(endpoint);
        }

        Change(_ => ImmutableSortedDictionary.CreateRange(StringComparer.Ordinal, next.Select(endpoint => KeyValuePair.Create(endpoint.Id, endpoint))));
    }

    /// <summary>Captures the endpoints and their change token together.</summary>
    /// <returns>The endpoints and the token for that snapshot.</returns>
    internal (IReadOnlyList<ModelEndpoint> Endpoints, IChangeToken Token) CaptureSnapshot()
    {
        lock (_lock)
        {
            return (All, _generation.Token);
        }
    }

    /// <summary>Checks whether the token still identifies the current registry generation.</summary>
    /// <param name="token">The token held by the caller.</param>
    /// <returns>Whether the token is current.</returns>
    internal bool IsCurrent(IChangeToken token)
    {
        lock (_lock)
        {
            return ReferenceEquals(token, _generation.Token);
        }
    }

    void Change(Func<ImmutableSortedDictionary<string, ModelEndpoint>, ImmutableSortedDictionary<string, ModelEndpoint>> change)
    {
        CancellationTokenSource previous;
        lock (_lock)
        {
            var next = change(_endpoints);
            if (ReferenceEquals(next, _endpoints) || Same(next, _endpoints))
            {
                return;
            }

            _endpoints = next;
            previous = _generation.Source;
            _generation = new();
        }

        previous.Cancel();
        previous.Dispose();
    }

    sealed class Generation
    {
        public Generation() => Token = new(Source.Token);

        public CancellationTokenSource Source { get; } = new();

        public CancellationChangeToken Token { get; }
    }
}
