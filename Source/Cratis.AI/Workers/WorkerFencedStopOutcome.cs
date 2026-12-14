// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The result of stopping an agent session's worker with a launch attempt fence.
/// </summary>
public enum WorkerFencedStopOutcome
{
    /// <summary>
    /// The runtime does not support fenced stops. Nothing was touched.
    /// </summary>
    Unsupported = 0,

    /// <summary>
    /// The observed workload was deleted or its removal was accepted.
    /// </summary>
    Removed,

    /// <summary>
    /// No workload held the name, or the observed workload disappeared or was replaced before deletion. A replacement is never targeted.
    /// </summary>
    AlreadyGone,

    /// <summary>
    /// The workload carries a stamp outside the fence. Nothing was touched.
    /// </summary>
    HeldByAnotherAttempt,

    /// <summary>
    /// The engine refused the removal, or the observed identity was missing so removal could not be fenced.
    /// </summary>
    Failed
}
