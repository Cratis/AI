// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// Limits a fenced stop to the caller's attempts and workloads without an attempt stamp.
/// </summary>
/// <param name="StampVariable">The name of the non-secret variable in <see cref="WorkerJob.EnvironmentVariables"/> that the caller stamped each launch's attempt into.</param>
/// <param name="Attempts">The set of attempts the caller is entitled to stop.</param>
public record WorkerAttemptFence(string StampVariable, IReadOnlySet<WorkerAttempt> Attempts)
{
    /// <summary>
    /// Validates the fence before a runtime inspects a workload.
    /// </summary>
    /// <param name="fence">The fence to validate.</param>
    /// <exception cref="ArgumentNullException">The fence or its set of attempts is null.</exception>
    /// <exception cref="ArgumentException">The stamp variable name is blank or contains an equals sign or NUL.</exception>
    internal static void Validate(WorkerAttemptFence fence)
    {
        ArgumentNullException.ThrowIfNull(fence);
        ArgumentNullException.ThrowIfNull(fence.Attempts);
        if (string.IsNullOrWhiteSpace(fence.StampVariable) || fence.StampVariable.AsSpan().ContainsAny('=', '\0'))
        {
            throw new ArgumentException("The stamp variable must be a non-blank environment variable name without '=' or NUL.", nameof(fence));
        }
    }

    /// <summary>
    /// Determines whether the fence allows removal of the observed workload.
    /// </summary>
    /// <param name="stamp">The observed environment variable value, if present.</param>
    /// <returns>Whether the workload is unstamped or belongs to an attempt in the fence.</returns>
    internal bool Releases(string? stamp) =>
        !Guid.TryParseExact(stamp, "D", out var attempt) || attempt == Guid.Empty || Attempts.Contains(attempt);
}
