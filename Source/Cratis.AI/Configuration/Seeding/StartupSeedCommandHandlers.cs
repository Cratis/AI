// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Arc.Commands.ModelBound;

namespace Cratis.AI.Configuration.Seeding;

/// <summary>
/// In-process handler lookup for startup seeding only; these commands are deliberately not discovered
/// by Arc, so they are never mapped to HTTP, introspection, OpenAPI or proxies.
/// </summary>
internal sealed class StartupSeedCommandHandlers : ICommandHandlerProviders
{
    static readonly Dictionary<Type, ICommandHandler> _handlers = new[]
    {
        typeof(AddSeededOpenAIProvider),
        typeof(SeedAIProviderTierModels),
        typeof(SeedAgent)
    }.ToDictionary(type => type, type => (ICommandHandler)new ModelBoundCommandHandler(type, type.GetHandleMethod()));

    /// <inheritdoc/>
    public IEnumerable<ICommandHandler> Handlers => _handlers.Values;

    /// <inheritdoc/>
    public bool TryGetHandlerFor(object command, [NotNullWhen(true)] out ICommandHandler? handler) =>
        _handlers.TryGetValue(command.GetType(), out handler);
}
