// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// The kind of container runtime a consumer schedules workers on.
/// </summary>
public enum ContainerRuntimeType
{
    /// <summary>
    /// Detect the environment automatically - Kubernetes when running in a cluster, otherwise the local Docker daemon.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// The local Docker daemon - the default when running and testing locally.
    /// </summary>
    Docker = 1,

    /// <summary>
    /// A Kubernetes cluster - the typical production environment.
    /// </summary>
    Kubernetes = 2,
}

/// <summary>
/// The configuration for the container runtime workers are scheduled on, bound from a consumer's
/// <c>ContainerRuntime</c> configuration section. Ported from Direct's
/// <c>Containers.ContainerRuntimeOptions</c> (plan Section 5.6) - the incident-derived remarks behind
/// the resource fields are preserved verbatim, since they are the reasoning, not the product.
/// </summary>
public class WorkerRuntimeOptions
{
    /// <summary>
    /// The configuration section name the options are bound from.
    /// </summary>
    public const string SectionName = "Cratis:AI:ContainerRuntime";

    /// <summary>
    /// Gets or sets the kind of runtime to use.
    /// </summary>
    public ContainerRuntimeType Type { get; set; } = ContainerRuntimeType.Auto;

    /// <summary>
    /// Gets or sets the Docker daemon endpoint. Defaults to the <c>DOCKER_HOST</c> environment
    /// variable when set, otherwise the platform's local daemon socket.
    /// </summary>
    public string? DockerEndpoint { get; set; }

    /// <summary>
    /// Opts Docker workers into dropping all capabilities and disallowing privilege escalation.
    /// Defaults to false until end-to-end image compatibility has been proven. Set false to opt out.
    /// Kubernetes security configuration is unchanged.
    /// </summary>
    public bool DockerHardeningEnabled { get; set; }

    /// <summary>
    /// Gets or sets the operator-provisioned public package seed generation for eligible Docker workers.
    /// Use a nonzero lowercase GUID in N format. Null or empty (the default) disables the seed.
    /// Kubernetes ignores this setting.
    /// </summary>
    public string? DockerPublicPackageSeedGeneration { get; set; }

    /// <summary>
    /// Gets or sets the trusted absolute root for Docker host-prepared workspaces, configured at
    /// Cratis:AI:ContainerRuntime:HostWorkspaceRoot. Null or empty disables the mode. Workspaces must
    /// be existing direct children without symlinks/reparse points and with a non-symlink .git
    /// entry. Git metadata is mounted read-only; results remain uncommitted. The host must keep
    /// paths and metadata stable between validation and mounting. Kubernetes does not support it.
    /// </summary>
    public string? HostWorkspaceRoot { get; set; }

    /// <summary>
    /// Gets or sets the Kubernetes namespace worker jobs are created in.
    /// </summary>
    public string KubernetesNamespace { get; set; } = "default";

    /// <summary>
    /// Gets or sets the Kubernetes Job deadline, defaulting to 48 hours. A positive
    /// <see cref="WorkerJob.Deadline"/> overrides it. Non-positive option values use 48 hours.
    /// Docker has no equivalent and ignores this setting.
    /// </summary>
    public TimeSpan WorkerDeadline { get; set; } = TimeSpan.FromHours(48);

    /// <summary>
    /// Gets or sets the path to a shared repository-cache volume, mounted read-only into every
    /// worker container so its checkout can <c>git clone --shared</c> against it rather than
    /// cloning fresh from GitHub every run. Unset (the default) omits the mount and
    /// <see cref="RepositoryCacheEnvironmentVariable"/> entirely, so the specification comes out
    /// byte-identical to before this setting existed. Host path and container path are the same for
    /// both runtimes, which only works when the consumer's own process and the Docker daemon see the
    /// same filesystem path.
    /// </summary>
    public string? RepositoryCachePath { get; set; }

    /// <summary>
    /// Gets or sets the environment variable name a consumer's own <c>entrypoint.sh</c> reads the
    /// mounted <see cref="RepositoryCachePath"/> from. Configurable rather than fixed - this names a
    /// consumer-owned contract, not a package one: Direct's own harness still reads
    /// <c>DIRECT_REPOSITORY_CACHE</c> literally (see decision 0010 on why the harness's env-var
    /// contract was deliberately not renamed alongside the images themselves). Unset (the default)
    /// omits the environment variable even when <see cref="RepositoryCachePath"/> is set.
    /// </summary>
    public string? RepositoryCacheEnvironmentVariable { get; set; }

    /// <summary>
    /// Gets or sets the name of the shared repository-cache <c>PersistentVolumeClaim</c> to mount, for
    /// the Kubernetes runtime - referenced by name only, provisioned by the consumer's own
    /// infrastructure. Unset (the default) with <see cref="RepositoryCachePath"/> set is a
    /// configuration error the Kubernetes runtime surfaces rather than guesses at.
    /// </summary>
    public string? RepositoryCacheClaimName { get; set; }

    /// <summary>
    /// Gets or sets the name of the <c>kubernetes.io/dockerconfigjson</c> Secret worker jobs pull their
    /// image with. Unset (the default) omits <c>imagePullSecrets</c> from the job spec entirely, which is
    /// correct for a public worker image; a worker image served from a private registry needs this set to
    /// the pull secret the consumer's own deployment creates in the same namespace. Only meaningful for
    /// the Kubernetes runtime.
    /// </summary>
    public string? ImagePullSecretName { get; set; }

    /// <summary>
    /// Gets or sets the node pool workload worker Jobs are pinned to via a <c>workload</c> node
    /// selector plus a matching toleration - a label/taint convention for keeping bursty agent-session
    /// workloads off the nodes running the consumer's own services on a shared cluster. Unset or empty
    /// (the default) omits the node selector and toleration entirely, so a worker Job can land on any
    /// node - correct for a cluster that has no such node pool. Only meaningful for the Kubernetes
    /// runtime.
    /// </summary>
    public string? NodePoolWorkload { get; set; }

    /// <summary>
    /// Gets or sets the Kubernetes PriorityClass name for worker pods. Null, empty, or whitespace
    /// (the default) omits <c>priorityClassName</c>. The cluster owner provisions the class; the
    /// runtime does not validate that it exists. Docker ignores this setting.
    /// </summary>
    public string? PriorityClassName { get; set; }

    /// <summary>
    /// Gets or sets the CPU a worker container reserves, as a Kubernetes quantity (<c>"1"</c>,
    /// <c>"500m"</c>). Unset (the default) declares no request.
    /// </summary>
    /// <remarks>
    /// The request is what the scheduler prices a worker at, and pricing it at zero is what let a
    /// whole fleet stack onto one node until its kubelet stopped reporting - three times in one day
    /// for the donor deployment this was ported from (Cratis/Stagehand#438). Measured over 12 hours
    /// across 105 workers there, a worker's CPU peak was 0.36 cores at the median and 3.10 at the
    /// maximum, so a request near the median with a limit above it spreads them without stalling the
    /// long tail.
    /// </remarks>
    public string? CpuRequest { get; set; }

    /// <summary>
    /// Gets or sets the CPU ceiling a worker container is throttled to, as a Kubernetes quantity.
    /// Unset (the default) declares no limit.
    /// </summary>
    /// <remarks>
    /// CPU is compressible: exceeding this limit slows a worker down, it never kills it. That makes a
    /// CPU limit the one bound that can protect a node's kubelet from a busy worker without ever
    /// costing an agent session - unlike <see cref="MemoryLimit"/>, which kills.
    /// </remarks>
    public string? CpuLimit { get; set; }

    /// <summary>
    /// Gets or sets the memory a worker container reserves, as a Kubernetes quantity (<c>"2Gi"</c>).
    /// Unset (the default) declares no request.
    /// </summary>
    public string? MemoryRequest { get; set; }

    /// <summary>
    /// Gets or sets the memory ceiling a worker container is killed at, as a Kubernetes quantity.
    /// Unset (the default) declares no limit.
    /// </summary>
    /// <remarks>
    /// Memory is not compressible: a worker that crosses this is OOM-killed outright, losing the
    /// agent session. Size it against the observed peak rather than the median - over 12 hours across
    /// 130 workers in the donor deployment the median peak was 475 MiB but the maximum was 3529 MiB,
    /// so a 2 GiB ceiling would have killed roughly one run in five.
    /// </remarks>
    public string? MemoryLimit { get; set; }

    /// <summary>
    /// Gets or sets the ephemeral storage a worker container reserves, as a Kubernetes quantity
    /// (<c>"3Gi"</c>). Unset (the default) declares no request.
    /// </summary>
    /// <remarks>
    /// A worker's repository clone and build output land on ephemeral storage, and pricing it at
    /// zero is what emptied node disks and evicted pods across two incidents in the donor deployment
    /// (Cratis/Stagehand#438: <c>Container worker was using 2521252Ki, request is 0</c>).
    /// </remarks>
    public string? EphemeralStorageRequest { get; set; }

    /// <summary>
    /// Gets or sets the ephemeral storage ceiling a worker container is evicted at, as a Kubernetes
    /// quantity (<c>"20Gi"</c>). Unset (the default) declares no limit.
    /// </summary>
    /// <remarks>
    /// A build's checkout and output land on ephemeral storage rather than a sized volume, so an
    /// unbounded worker can fill a node's disk one build at a time - the same incident
    /// <see cref="EphemeralStorageRequest"/> documents. Generous relative to the request: builds
    /// churn (dependency restores, incremental output, node_modules) well above their steady-state
    /// footprint, and the limit's job is to turn a runaway outlier into its own eviction rather than
    /// bound the ordinary case (Cratis/Stagehand#461).
    /// </remarks>
    public string? EphemeralStorageLimit { get; set; }

    /// <summary>
    /// Gets or sets the resource requests and limits of a <see cref="WorkerSize.Light"/> worker.
    /// </summary>
    /// <remarks>
    /// A resource with only a light request uses that request as its limit. A light limit on its own
    /// lowers the inherited request if needed. An undeclared resource inherits both standard values.
    /// </remarks>
    public WorkerSizeResources? Light { get; set; }

    /// <summary>
    /// Gets or sets the resource requests and limits of a <see cref="WorkerSize.Heavy"/> worker.
    /// </summary>
    /// <remarks>
    /// An inherited request or limit adjusts if needed to honor an explicitly configured counterpart.
    /// Leave this section unset to use the standard resources for heavy jobs.
    /// </remarks>
    public WorkerSizeResources? Heavy { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of unfinished <see cref="WorkerSize.Heavy"/> workers in the namespace.
    /// Unset (the default) means there is no cap. Only the Kubernetes runtime uses this setting; Docker ignores sizes.
    /// </summary>
    /// <remarks>
    /// At the cap, a heavy job returns <see cref="WorkerLaunchOutcome.RefusedByCluster"/> so the caller leaves it
    /// scheduled and retries. This is best effort: concurrent launches can exceed the cap before their pods appear.
    /// </remarks>
    public int? MaximumHeavyWorkers { get; set; }

    /// <summary>
    /// Gets or sets the storage class each worker's workspace volume is provisioned from. Unset (the
    /// default) keeps the workspace in the container's writable layer. Only meaningful for the
    /// Kubernetes runtime, and only together with <see cref="ScratchSize"/>.
    /// </summary>
    /// <remarks>
    /// With a volume of its own, a worker's checkout and build output no longer count against the
    /// node's disk, so <see cref="EphemeralStorageLimit"/> only has to cover what the worker writes
    /// outside the workspace - its home directory's package caches. See <see cref="WorkerScratch"/>.
    /// </remarks>
    public string? ScratchStorageClassName { get; set; }

    /// <summary>
    /// Gets or sets the size of each worker's workspace volume, as a Kubernetes quantity
    /// (<c>"30Gi"</c>). Only meaningful together with <see cref="ScratchStorageClassName"/>.
    /// </summary>
    public string? ScratchSize { get; set; }

    /// <summary>
    /// Gets or sets how long a worker that is shutting down is given to finish doing so before its
    /// leftovers are removed by force.
    /// </summary>
    /// <remarks>
    /// A worker Job is named after the session it runs, so its name is taken until it has finished
    /// terminating - which is why a re-dispatch that collides with one leaves the work scheduled and
    /// tries again later. That is right for a worker that is genuinely on its way out, and wrong
    /// forever for one that is not: Kubernetes waits for confirmation that the Job's pod is gone, and
    /// a pod on a node that has stopped reporting can never give it. The grace is what separates the
    /// two, so it is comfortably longer than the pod's own termination grace
    /// (<c>TerminationGracePeriodSeconds</c>) plus the time Kubernetes needs to act on it. Only
    /// meaningful for the Kubernetes runtime; the Docker runtime removes a container by force anyway.
    /// </remarks>
    public TimeSpan StuckWorkerGrace { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets a worker's resource requests and limits for the given size.
    /// </summary>
    /// <remarks>
    /// For each resource, use both values if specified, or both standard values if neither is specified.
    /// If just one value is specified, lower the inherited request or raise the inherited limit if needed.
    /// Light requests without a limit use the request as the limit instead of inheriting the standard limit.
    /// </remarks>
    /// <param name="size">The <see cref="WorkerSize"/>.</param>
    /// <returns>The <see cref="WorkerResources"/> to declare on the container.</returns>
    public WorkerResources ResourcesFor(WorkerSize size)
    {
        var own = size switch
        {
            WorkerSize.Light => Light,
            WorkerSize.Heavy => Heavy,
            _ => null
        };

        if (own is null)
        {
            return new WorkerResources(CpuRequest, CpuLimit, MemoryRequest, MemoryLimit, EphemeralStorageRequest, EphemeralStorageLimit);
        }

        var isLight = size == WorkerSize.Light;
        var cpu = ResolvePair((own.CpuRequest, own.CpuLimit), (CpuRequest, CpuLimit), isLight);
        var memory = ResolvePair((own.MemoryRequest, own.MemoryLimit), (MemoryRequest, MemoryLimit), isLight);
        var storage = ResolvePair((own.EphemeralStorageRequest, own.EphemeralStorageLimit), (EphemeralStorageRequest, EphemeralStorageLimit), isLight);
        return new WorkerResources(cpu.Request, cpu.Limit, memory.Request, memory.Limit, storage.Request, storage.Limit);
    }

    static (string? Request, string? Limit) ResolvePair(
        (string? Request, string? Limit) own,
        (string? Request, string? Limit) standard,
        bool isLight)
    {
        var (request, limit) = own;
        var (standardRequest, standardLimit) = standard;
        if (string.IsNullOrWhiteSpace(request))
        {
            return string.IsNullOrWhiteSpace(limit)
                ? (standardRequest, standardLimit)
                : (WorkerResourceQuantity.IsGreater(standardRequest, limit) ? limit : standardRequest, limit);
        }

        if (string.IsNullOrWhiteSpace(limit))
        {
            var useRequestAsLimit = isLight
                ? WorkerResourceQuantity.TryParse(request, out _)
                : WorkerResourceQuantity.IsGreater(request, standardLimit);
            return (request, useRequestAsLimit ? request : standardLimit);
        }

        return (request, limit);
    }
}
