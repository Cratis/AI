// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The identity of one launch attempt of a session's worker, as the launcher stamped it.
/// </summary>
/// <param name="Value">The underlying value.</param>
public record WorkerAttempt(Guid Value) : ConceptAs<Guid>(Value)
{
    /// <summary>
    /// The value representing an unset attempt identity.
    /// </summary>
    public static readonly WorkerAttempt NotSet = new(Guid.Empty);

    /// <summary>
    /// Implicitly convert from <see cref="Guid"/> to <see cref="WorkerAttempt"/>.
    /// </summary>
    /// <param name="value">The value to convert from.</param>
    public static implicit operator WorkerAttempt(Guid value) => new(value);
}
