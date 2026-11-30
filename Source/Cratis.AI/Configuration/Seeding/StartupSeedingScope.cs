// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Configuration.Seeding;

/// <summary>
/// Marks the execution context in which startup seed commands are allowed to run.
/// </summary>
internal sealed class StartupSeedingScope : IDisposable
{
    static readonly AsyncLocal<StartupSeedingScope?> _current = new();

    readonly StartupSeedingScope? _previous;
    volatile bool _active = true;

    StartupSeedingScope()
    {
        _previous = _current.Value;
        _current.Value = this;
    }

    /// <summary>
    /// Gets a value indicating whether startup seeding is active in the current execution context.
    /// </summary>
    internal static bool IsActive => _current.Value is { _active: true };

    /// <summary>
    /// Opens a startup seeding scope in the current execution context.
    /// </summary>
    /// <returns>The scope to dispose when startup seeding ends.</returns>
    internal static StartupSeedingScope Begin() => new();

    /// <inheritdoc/>
    public void Dispose()
    {
        // Revoke inherited execution contexts too, not just the current one.
        _active = false;
        _current.Value = _previous;
    }
}
