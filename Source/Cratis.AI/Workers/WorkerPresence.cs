// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The observed state of an agent session's worker resources.
/// </summary>
public enum WorkerPresence
{
    /// <summary>
    /// The runtime cannot tell. This must never be interpreted as a dead worker.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The worker is running or still expected to run.
    /// </summary>
    Running,

    /// <summary>
    /// The worker finished or died and still has resources, or the runtime could not prove absence.
    /// </summary>
    Exited,

    /// <summary>
    /// No worker resources exist, so there is nothing to clean up.
    /// </summary>
    Absent
}
