// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The host's classification of a worker workload for credentialed launches.
/// </summary>
public enum WorkerTrust
{
    /// <summary>
    /// The host has not vouched for the workload to receive credentials.
    /// </summary>
    Untrusted = 0,

    /// <summary>
    /// The host vouches for the workload to receive credentials, subject to the existing launch checks.
    /// </summary>
    Trusted
}
