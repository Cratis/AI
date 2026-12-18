// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// What a worker of one <see cref="WorkerSize"/> reserves and is bounded by, as Kubernetes quantities.
/// </summary>
/// <remarks>
/// Each resource with no overrides inherits both standard values. If only the request or limit is set, the other
/// value is inherited and adjusted if needed so the request does not exceed the limit. For a light worker, setting
/// only a request uses it as the limit instead. If both values are set, the request must not exceed the limit.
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
