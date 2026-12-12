// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// What a worker of one <see cref="WorkerSize"/> reserves and is bounded by, as Kubernetes quantities.
/// </summary>
/// <remarks>
/// Every value is optional. A value that is unset falls back to the same value of the standard size, so declaring only the
/// CPU and memory of the light size is enough and cannot leave its storage unpriced.
/// </remarks>
public class WorkerSizeResources
{
    /// <summary>Gets or sets the CPU reserved, as a Kubernetes quantity (<c>"100m"</c>).</summary>
    public string? CpuRequest { get; set; }

    /// <summary>Gets or sets the CPU ceiling the container is throttled to.</summary>
    public string? CpuLimit { get; set; }

    /// <summary>Gets or sets the memory reserved, as a Kubernetes quantity (<c>"512Mi"</c>).</summary>
    public string? MemoryRequest { get; set; }

    /// <summary>Gets or sets the memory ceiling the container is killed at.</summary>
    public string? MemoryLimit { get; set; }

    /// <summary>Gets or sets the ephemeral storage reserved.</summary>
    public string? EphemeralStorageRequest { get; set; }

    /// <summary>Gets or sets the ephemeral storage ceiling the container is evicted at.</summary>
    public string? EphemeralStorageLimit { get; set; }
}
