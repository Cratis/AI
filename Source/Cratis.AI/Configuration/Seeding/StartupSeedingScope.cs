// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Configuration.Seeding;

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

    internal static bool IsActive => _current.Value is { _active: true };

    internal static StartupSeedingScope Begin() => new();

    public void Dispose()
    {
        // Revoke inherited execution contexts too, not just the current one.
        _active = false;
        _current.Value = _previous;
    }
}
