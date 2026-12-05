// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The result of asking a runtime to remove an agent session's worker resources.
/// </summary>
public enum WorkerPurgeOutcome
{
    /// <summary>
    /// The purge completed, but the runtime cannot say what it removed.
    /// </summary>
    Unconfirmed = 0,

    /// <summary>
    /// The runtime accepted deletion of worker resources without a reported failure.
    /// </summary>
    Removed,

    /// <summary>
    /// The runtime found no worker resources to remove.
    /// </summary>
    NothingToRemove,

    /// <summary>
    /// The runtime could not complete cleanup. Some resources may have been removed.
    /// </summary>
    Failed
}
