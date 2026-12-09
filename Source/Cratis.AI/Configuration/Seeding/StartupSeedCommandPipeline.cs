// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.Seeding;

/// <summary>
/// Isolates startup seed dispatch from the host pipeline while using the same Arc execution services.
/// </summary>
/// <param name="Pipeline">The pipeline used only by <see cref="AISeeder"/>.</param>
internal sealed record StartupSeedCommandPipeline(ICommandPipeline Pipeline)
{
    /// <summary>
    /// Creates the startup pipeline with only the three package-owned seed handlers.
    /// </summary>
    /// <param name="services">The root provider, as for the host's singleton command pipeline.</param>
    /// <returns>The dedicated startup seed pipeline.</returns>
    internal static StartupSeedCommandPipeline Create(IServiceProvider services) =>
        new(ActivatorUtilities.CreateInstance<CommandPipeline>(services, new StartupSeedCommandHandlers()));
}
