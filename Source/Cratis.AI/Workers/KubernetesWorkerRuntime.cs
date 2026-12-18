// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Cratis.AI.Providers;
using Cratis.AI.Usage;
using k8s;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers;

/// <summary>
/// An <see cref="IWorkerRuntime"/> that launches worker containers as Kubernetes jobs - the
/// runtime used when a consumer runs in a cluster. Ported from Direct's
/// <c>Work.Workers.KubernetesWorkerRuntime</c> (plan Section 5.6), <c>WorkId</c> generalized to
/// <see cref="AgentSessionId"/> and <c>ContainerRuntimeOptions</c> to <see cref="WorkerRuntimeOptions"/>.
/// </summary>
/// <param name="options">The <see cref="WorkerRuntimeOptions"/> configuring the namespace.</param>
/// <param name="logger">The logger.</param>
/// <param name="clientFactory">
/// Builds the <see cref="IKubernetes"/> client one operation talks to the cluster through -
/// <see langword="null"/> (the default) uses the real <see cref="KubernetesClientFactory"/>. The
/// seam exists so a spec can substitute a fake client and exercise <see cref="Launch"/>'s decision not
/// to delete a live worker, without either shape needing to know about the other's reason for being.
/// </param>
/// <param name="memberAccess">Fresh provider access for the ambient initiator; absent means denied.</param>
public class KubernetesWorkerRuntime(
    IOptions<WorkerRuntimeOptions> options,
    ILogger<KubernetesWorkerRuntime> logger,
    IKubernetesClientFactory? clientFactory = null,
    IProviderMemberAccess? memberAccess = null) : IWorkerRuntime
{
    const string SecretVolumeName = "agent-secrets";
    const string WorkerContainerName = "worker";

    /// <summary>
    /// The pod label, and NetworkPolicy selector, identifying a worker pod. Renamed from Direct's
    /// original <c>direct.cratis.io/workload</c> to be product-neutral - a consumer's own
    /// NetworkPolicy (or equivalent) must select on this exact value once it adopts this runtime.
    /// </summary>
    const string WorkerWorkloadLabel = "cratis.io/agent-workload";
    const string WorkerWorkloadLabelValue = "worker";

    /// <summary>
    /// The node label, and matching toleration key, that pins a worker Job to a node pool - a
    /// cross-repository contract with whatever Pulumi program provisions the cluster's node pools.
    /// Both sides must agree on it exactly.
    /// </summary>
    const string NodePoolLabelKey = "workload";

    /// <summary>
    /// How long Kubernetes waits between the SIGTERM it sends a stopped or evicted worker pod and
    /// the SIGKILL that follows it.
    /// </summary>
    /// <remarks>
    /// A worker's commits only leave its throwaway container because <c>entrypoint.sh</c> pushes
    /// them, and on a stop or an eviction it does that from its SIGTERM trap - so this window is how
    /// long that push has to finish before the container, and everything committed in it, is
    /// destroyed. The Kubernetes default is 30 seconds, which is a push of a large repository over
    /// HTTPS on a bad day; this is deliberately generous because it costs nothing when it is not
    /// needed. Kubernetes stops waiting the moment the process exits, and the entrypoint exits as
    /// soon as it has pushed.
    /// </remarks>
    const long TerminationGracePeriodSeconds = 120;

    /// <summary>
    /// The hard ceiling Kubernetes itself enforces on how long a worker Job's pod may run before the
    /// Job is marked <c>Failed</c>, whatever the pod's own state.
    /// </summary>
    /// <remarks>
    /// A last-resort net rather than the primary defense - a consumer's own scheduling options and
    /// the <c>HasStarted</c>-driven startup grace already cover the ordinary cases from inside its
    /// own process. This exists for the case those cannot: on 2026-09-02 the donor deployment's own
    /// backend pod could not start at all (an unreachable NFS export), so nothing in the process was
    /// running to notice six worker pods stuck in <c>ContainerCreating</c> for over ninety minutes -
    /// the one thing that kept working throughout was the Kubernetes control plane itself. Sized
    /// generously above the donor's own scheduling-duration default so it never fires ahead of the
    /// ordinary sweep; it only acts when nothing else can. Once it fires, the Job moves to
    /// <c>Failed</c>, which flows into the existing <see cref="Aliveness"/> recovery path once the
    /// consumer's own process is healthy again to see it.
    /// </remarks>
    const long DefaultDeadlineSeconds = 48 * 60 * 60;

    // Reserve 16 KiB below the 1 MiB Secret limit for serialization and metadata overhead.
    const long MountedFileByteLimit = (1024 * 1024) - (16 * 1024);

    /// <summary>
    /// The numeric UID (and GID) the <c>agent</c> user is pinned to, both here and in
    /// <c>Source/AgentHarnesses/Dockerfile.base</c>'s <c>useradd --uid</c>. The two must stay in
    /// lockstep: see the comment on <see cref="BuildJobSpecification"/>'s <c>SecurityContext</c> for
    /// why a numeric UID has to be pinned at all, and why it isn't 1000 or 1654.
    /// </summary>
    const long AgentUid = 1655;

    /// <summary>The pod label naming the <see cref="WorkerSize"/> of a worker that is not the standard size.</summary>
    public const string WorkerSizeLabel = "cratis.ai/worker-size";

    readonly IKubernetesClientFactory _clients = clientFactory ?? new KubernetesClientFactory();

    /// <summary>Gets the management label shared by worker resources.</summary>
    internal static Dictionary<string, string> ManagedByCratisAI => new() { ["app.kubernetes.io/managed-by"] = "cratis-ai-agents" };

    // A dedicated pod label is the stable NetworkPolicy identity for callback traffic. The broader
    // managed-by label also appears on Jobs and Secrets and may legitimately grow to cover other
    // consumer-created pods; it is therefore not a safe long-term authorization selector.
    static Dictionary<string, string> WorkerPodLabels => new(ManagedByCratisAI)
    {
        [WorkerWorkloadLabel] = WorkerWorkloadLabelValue
    };

    // Separate preferred terms express OR; expressions inside a single selector would express AND.
    // An empty namespace selector selects every namespace, unlike an omitted selector.
    static V1Affinity BatchPodAffinity => new()
    {
        PodAffinity = new V1PodAffinity
        {
            PreferredDuringSchedulingIgnoredDuringExecution = new Dictionary<string, string>
            {
                ["actions-ephemeral-runner"] = "True",
                ["app.kubernetes.io/managed-by"] = "cratis-ai-agents"
            }.Select(label => new V1WeightedPodAffinityTerm
            {
                Weight = 100,
                PodAffinityTerm = new V1PodAffinityTerm
                {
                    TopologyKey = "kubernetes.io/hostname",
                    NamespaceSelector = new V1LabelSelector(),
                    LabelSelector = new V1LabelSelector
                    {
                        MatchLabels = new Dictionary<string, string> { [label.Key] = label.Value }
                    }
                }
            }).ToList()
        }
    };

    /// <summary>
    /// Builds the Job specification for a worker - the object that ends up in
    /// <c>kubectl get job -o yaml</c>, and therefore the one that must carry no credential.
    /// </summary>
    /// <param name="job">The worker job to describe.</param>
    /// <param name="repositoryCachePath">
    /// The path to mount the shared repository cache at, from
    /// <see cref="WorkerRuntimeOptions.RepositoryCachePath"/> - <see langword="null"/> or empty (the
    /// default) omits the volume, its mount and the repository-cache environment variable entirely.
    /// Local/Docker dev leaves this unset and is unaffected.
    /// </param>
    /// <param name="repositoryCacheClaimName">
    /// The name of the <c>PersistentVolumeClaim</c> to mount, from
    /// <see cref="WorkerRuntimeOptions.RepositoryCacheClaimName"/>.
    /// </param>
    /// <param name="repositoryCacheEnvironmentVariable">
    /// The environment variable name a consumer's own <c>entrypoint.sh</c> reads the mounted cache
    /// path from, from <see cref="WorkerRuntimeOptions.RepositoryCacheEnvironmentVariable"/>.
    /// </param>
    /// <param name="imagePullSecretName">
    /// The name of the <c>kubernetes.io/dockerconfigjson</c> Secret to pull the worker image with, from
    /// <see cref="WorkerRuntimeOptions.ImagePullSecretName"/> - <see langword="null"/> or empty (the
    /// default) omits <c>imagePullSecrets</c> entirely, correct for a public worker image.
    /// </param>
    /// <param name="nodePoolWorkload">
    /// The node pool workload to pin the Job to, from <see cref="WorkerRuntimeOptions.NodePoolWorkload"/> -
    /// <see langword="null"/> or empty (the default) omits the node selector and toleration entirely, so
    /// the Job can land on any node.
    /// </param>
    /// <param name="resources">
    /// What the worker container reserves and is bounded by, from the worker-runtime options -
    /// <see langword="null"/> or <see cref="WorkerResources.None"/> declares nothing.
    /// </param>
    /// <param name="scratch">
    /// The per-worker volume the workspace lives on, from the worker-runtime options -
    /// <see langword="null"/> or <see cref="WorkerScratch.None"/> keeps the workspace in the
    /// container's writable layer.
    /// </param>
    /// <param name="workerDeadline">The default Kubernetes Job deadline. Non-positive values use 48 hours; a positive job deadline takes precedence.</param>
    /// <param name="priorityClassName">The worker pod's PriorityClass name. Null, empty, or whitespace omits the field.</param>
    /// <returns>The Job specification.</returns>
    public static V1Job BuildJobSpecification(
        WorkerJob job,
        string? repositoryCachePath = null,
        string? repositoryCacheClaimName = null,
        string? repositoryCacheEnvironmentVariable = null,
        string? imagePullSecretName = null,
        string? nodePoolWorkload = null,
        WorkerResources? resources = null,
        WorkerScratch? scratch = null,
        TimeSpan? workerDeadline = null,
        string? priorityClassName = null) => BuildJobSpecificationFromParameters(job, new JobSpecificationParameters
        {
            RepositoryCachePath = repositoryCachePath,
            RepositoryCacheClaimName = repositoryCacheClaimName,
            RepositoryCacheEnvironmentVariable = repositoryCacheEnvironmentVariable,
            ImagePullSecretName = imagePullSecretName,
            NodePoolWorkload = nodePoolWorkload,
            Resources = resources,
            Scratch = scratch,
            WorkerDeadline = workerDeadline,
            PriorityClassName = priorityClassName
        });

    /// <summary>
    /// Whether a worker's Job is still going to produce something.
    /// </summary>
    /// <param name="job">The Job as the API server has it.</param>
    /// <returns><see langword="true"/> when alive, <see langword="false"/> when gone, <see langword="null"/> when it cannot be told.</returns>
    /// <remarks>
    /// <c>Active</c> counts pods that are running. A Job with no active pod and no recorded success
    /// or failure is between attempts, which is still alive as far as the work is concerned -
    /// Kubernetes will start the next pod itself.
    /// <para>
    /// Unless it is on its way out. A Job being deleted will start nothing further whatever its
    /// counters say - and its counters say exactly the same thing as one waiting to start a pod: no
    /// active, no succeeded, no failed. Reading that as alive is what left six sessions
    /// <c>Running</c> against pods evicted from an unreachable node on 2026-09-01: nothing resumed
    /// them, because nothing believed they had stopped, and the only thing that would ever have
    /// moved them was a duration sweep hours later.
    /// </para>
    /// </remarks>
    public static bool? Aliveness(V1Job? job)
    {
        if (job?.Status is not { } status)
        {
            return null;
        }

        var active = (status.Active ?? 0) > 0;

        return job.Metadata?.DeletionTimestamp is not null
            ? active
            : active || ((status.Succeeded ?? 0) == 0 && (status.Failed ?? 0) == 0);
    }

    /// <summary>
    /// Whether a worker's pod has actually started, as distinct from <see cref="Aliveness"/> - a Job's
    /// counters read exactly the same for "about to start a pod" and "pod stuck in <c>Pending</c> and
    /// never leaving it", so this asks the pod itself.
    /// </summary>
    /// <param name="pod">The worker's pod, as the API server has it - the first one <c>job-name</c>
    /// selects, since a worker Job never has more than one.</param>
    /// <returns><see langword="true"/> when started, <see langword="false"/> when confirmed still
    /// <c>Pending</c>, <see langword="null"/> when there is no pod to ask.</returns>
    public static bool? Started(V1Pod? pod)
    {
        if (pod is null)
        {
            // No pod at all is unknown rather than "not started" - the Job may not have created one
            // yet, or it has already been cleaned up. Neither says anything about whether the
            // container itself ever ran.
            return null;
        }

        return pod.Status?.Phase != "Pending";
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Returns <see cref="WorkerLaunchOutcome.RefusedByCluster"/> rather than throwing when the
    /// launch failed for a reason that is about the cluster rather than the work - the caller's
    /// correct response (leave the work scheduled, try again next pass) is exactly the same
    /// anticipated, recoverable branch as <see cref="WorkerLaunchOutcome.StillGoingAway"/>, not a
    /// genuinely unrecoverable condition.
    /// </remarks>
    public async Task<WorkerLaunchOutcome> Start(WorkerJob job, CancellationToken cancellationToken = default)
    {
        if (!await WorkerProviderAccess.IsAllowed(job, memberAccess))
        {
            return WorkerLaunchOutcome.ProviderAccessDenied;
        }
        var verdict = HostWorkspace.Validate(job, options.Value.HostWorkspaceRoot);
        if (verdict.Kind != HostWorkspaceVerdictKind.NotHostPrepared)
        {
            logger.InvalidHostWorkspace(job.Session, verdict.Kind == HostWorkspaceVerdictKind.Valid ? HostWorkspaceVerdictKind.UnsupportedRuntime : verdict.Kind);
            return WorkerLaunchOutcome.InvalidWorkspace;
        }
        if (!WorkerCacheMounts.TryCreate(job.Cache, out var cache))
        {
            logger.InvalidWorkerCache(job.Session, cache.Reason);
            return WorkerLaunchOutcome.InvalidCache;
        }
        WorkerSecrets.ValidateNames(job.Secrets, options.Value.RepositoryCacheEnvironmentVariable);
        var files = BuildMountedFiles(job);
        var sizes = files.Select(file => new { file.Key, Bytes = (long)Encoding.UTF8.GetByteCount(file.Value) }).ToArray();
        var totalBytes = sizes.Sum(file => file.Bytes);
        if (totalBytes > MountedFileByteLimit)
        {
            var largestFiles = string.Join(", ", sizes.OrderByDescending(file => file.Bytes).Take(3).Select(file => $"{file.Key}: {file.Bytes} bytes"));
            logger.WorkerConfigurationTooLarge(job.Session, totalBytes, MountedFileByteLimit, largestFiles);
            return WorkerLaunchOutcome.ConfigurationTooLarge;
        }

        try
        {
            return await Launch(job, files, cancellationToken);
        }
        catch (Exception exception) when (IsAboutTheCluster(exception))
        {
            logger.WorkerLaunchRefusedByCluster(exception, job.Session);
            return WorkerLaunchOutcome.RefusedByCluster;
        }
    }

    static V1Job BuildJobSpecificationFromParameters(WorkerJob job, JobSpecificationParameters parameters)
    {
        WorkerSecrets.ValidateNames(job.Secrets, parameters.RepositoryCacheEnvironmentVariable);
        var name = DockerWorkerRuntime.NameFor(job.Session);
        var inputs = new SpecificationInputs
        {
            SecretName = parameters.SecretName ?? name,
            Cache = KubernetesWorkerCacheVolumes.Build(job, parameters.RepositoryCachePath, parameters.RepositoryCacheClaimName, parameters.RepositoryCacheEnvironmentVariable),
            CacheVariable = parameters.RepositoryCacheEnvironmentVariable,
            ImagePullSecret = parameters.ImagePullSecretName,
            NodePoolWorkload = parameters.NodePoolWorkload,
            PriorityClassName = parameters.PriorityClassName,
            Resources = parameters.Resources ?? WorkerResources.None,
            Workspace = parameters.Scratch ?? WorkerScratch.None
        };

        return new V1Job
        {
            Metadata = new V1ObjectMeta
            {
                Name = name,
                Labels = ManagedByCratisAI
            },
            Spec = new V1JobSpec
            {
                BackoffLimit = 0,
                TtlSecondsAfterFinished = 3600,
                ActiveDeadlineSeconds = DeadlineSeconds(job.Deadline, parameters.WorkerDeadline),
                Template = new V1PodTemplateSpec
                {
                    // The pod carries the label too, not just the Job. Kubernetes copies neither -
                    // it adds its own job-name and controller-uid and nothing else - and the spread
                    // constraint below selects on this one, so without it every worker is a topology
                    // domain of one and the constraint quietly does nothing.
                    Metadata = new V1ObjectMeta
                    {
                        Labels = job.Size == WorkerSize.Standard
                            ? WorkerPodLabels
                            : new Dictionary<string, string>(WorkerPodLabels) { [WorkerSizeLabel] = job.Size.ToString().ToLowerInvariant() },
                        Annotations = new Dictionary<string, string>
                        {
                            ["cluster-autoscaler.kubernetes.io/safe-to-evict"] = "false"
                        }
                    },
                    Spec = BuildPodSpecification(job, inputs)
                }
            }
        };
    }

    static V1PodSpec BuildPodSpecification(WorkerJob job, SpecificationInputs inputs)
    {
        var storage = BuildWorkerVolumes(job, inputs);
        return new V1PodSpec
        {
            RestartPolicy = "Never",
            PriorityClassName = string.IsNullOrWhiteSpace(inputs.PriorityClassName) ? null : inputs.PriorityClassName,

            // A worker runs untrusted, prompt-injectable model output (Cratis/Stagehand#246);
            // it has no legitimate reason to talk to the Kubernetes API, and an unmounted
            // token is one a foothold there cannot use to widen itself.
            AutomountServiceAccountToken = false,
            SecurityContext = BuildPodSecurityContext(),
            InitContainers = storage.InitContainers,
            TerminationGracePeriodSeconds = TerminationGracePeriodSeconds,
            Volumes = storage.Volumes,
            ImagePullSecrets = string.IsNullOrWhiteSpace(inputs.ImagePullSecret)
                ? null
                : [new V1LocalObjectReference { Name = inputs.ImagePullSecret }],
            NodeSelector = string.IsNullOrWhiteSpace(inputs.NodePoolWorkload)
                ? null
                : new Dictionary<string, string> { [NodePoolLabelKey] = inputs.NodePoolWorkload },
            Tolerations = string.IsNullOrWhiteSpace(inputs.NodePoolWorkload)
                ? null
                :
                [
                    new V1Toleration
                    {
                        Key = NodePoolLabelKey,
                        OperatorProperty = "Equal",
                        Value = inputs.NodePoolWorkload,
                        Effect = "NoSchedule"
                    }
                ],

            // Batch workers prefer nodes already running batch work, across namespaces.
            // Keep the existing soft spread for every other pool; neither preference
            // overrides resource requests or the node selector and toleration above.
            Affinity = inputs.NodePoolWorkload == "batch" ? BatchPodAffinity : null,
            TopologySpreadConstraints = inputs.NodePoolWorkload == "batch" ? null :
            [
                new V1TopologySpreadConstraint
                {
                    MaxSkew = 1,
                    TopologyKey = "kubernetes.io/hostname",
                    WhenUnsatisfiable = "ScheduleAnyway",
                    LabelSelector = new V1LabelSelector { MatchLabels = WorkerPodLabels }
                }
            ],
            Containers = [BuildWorkerContainer(job, inputs, storage.Mounts)]
        };
    }

    static (List<V1Volume> Volumes, List<V1VolumeMount> Mounts, List<V1Container>? InitContainers) BuildWorkerVolumes(WorkerJob job, SpecificationInputs inputs)
    {
        var volumes = new List<V1Volume>
        {
            new()
            {
                Name = SecretVolumeName,

                // Root owns mounted files; the pod's FsGroup gives the worker read access (0440).
                Secret = new V1SecretVolumeSource { SecretName = inputs.SecretName, DefaultMode = 288 }
            }
        };
        var mounts = new List<V1VolumeMount>
        {
            new() { Name = SecretVolumeName, MountPath = WorkerSecrets.Directory, ReadOnlyProperty = true }
        };
        if (inputs.Cache.Volume is not null)
        {
            volumes.Add(inputs.Cache.Volume);
            mounts.AddRange(inputs.Cache.Mounts);
        }
        List<V1Container>? initContainers = inputs.Cache.Verification is { } verification ? [verification] : null;
        if (inputs.Workspace.IsSet)
        {
            volumes.Add(inputs.Workspace.ToVolume());
            mounts.Add(inputs.Workspace.ToWorkspaceMount());
            (initContainers ??= []).Add(inputs.Workspace.ToInitContainer(job.Image));
        }
        return (volumes, mounts, initContainers);
    }

    static List<V1EnvVar> BuildWorkerEnvironment(WorkerJob job, SpecificationInputs inputs) =>
    [

        // Only non-secret configuration goes on the specification. The credentials arrive through
        // the mount above, so `kubectl get job -o yaml` shows a volume reference rather than a token.
        //
        // The prompt is left off it too, and for a harder reason than taste: a single environment
        // variable over MAX_ARG_STRLEN makes the kernel refuse the whole execve, so a large enough
        // prompt means the container never starts at all. It travels as a file - see
        // WorkerPromptFile - and what goes here is the path to it.
        .. job.EnvironmentVariables
            .Where(variable => variable.Key != WorkerPromptFile.LegacyVariableName &&
                !WorkerCacheMounts.IsEnvironmentVariable(variable.Key, inputs.CacheVariable))
            .Select(variable => new V1EnvVar { Name = variable.Key, Value = variable.Value }),
        new() { Name = WorkerSecrets.PathVariableName, Value = WorkerSecrets.Path },
        new() { Name = WorkerPromptFile.PathVariableName, Value = WorkerPromptFile.Path },
        .. inputs.Cache.Environment
    ];

    static V1PodSecurityContext BuildPodSecurityContext() => new()
    {
        // Every image this Job ever runs (Source/AgentHarnesses/Dockerfile.base and its
        // derivatives) ends its build with `USER agent` - a *named* user, not a numeric
        // one. The kubelet cannot resolve a name to a UID from outside the container to
        // verify RunAsNonRoot against, so with no RunAsUser here it refuses to start the
        // container at all: "container has runAsNonRoot and image has non-numeric user
        // (agent), cannot verify user is non-root" - every single time, not
        // intermittently. RunAsUser/RunAsGroup must therefore be pinned to the exact
        // numeric UID/GID `useradd` assigns `agent` in Dockerfile.base, and the two are
        // kept in lockstep deliberately: bump one, bump the other. It is 1655, not the
        // usual 1000, because the dotnet/sdk:10.0 base image already takes 1654 for its
        // own `app` user.
        //
        // ReadOnlyRootFilesystem is deliberately absent, unlike a terminal pod's: a
        // worker's whole job is to clone a repository and run its build into the
        // container's own writable layer, so a read-only root would fail every session
        // immediately. That layer's growth is what EphemeralStorageLimit bounds instead
        // (Cratis/Stagehand#461).
        RunAsNonRoot = true,
        RunAsUser = AgentUid,
        RunAsGroup = AgentUid,
        SeccompProfile = new V1SeccompProfile { Type = "RuntimeDefault" },

        // Mounted credentials and optional scratch storage need the worker's group.
        FsGroup = AgentUid,
        FsGroupChangePolicy = "OnRootMismatch"
    };

    static V1Container BuildWorkerContainer(WorkerJob job, SpecificationInputs inputs, List<V1VolumeMount> mounts) => new()
    {
        Name = WorkerContainerName,
        Image = job.Image,
        Env = BuildWorkerEnvironment(job, inputs),
        VolumeMounts = mounts,
        Resources = inputs.Resources.ToRequirements(),

        // The entrypoint hands the harness CLI its prompt through a pipe
        // whose writers are a session-long holder and a feeder reading the
        // container's real stdin through a dup'd fd (entrypoint.sh, run_pi/
        // run_claude_code). This container allocating stdin is what makes
        // that feeder actually receive steering lines: Docker's OpenStdin
        // keeps the stream open across attach sessions, and the Kubernetes
        // counterpart is Stdin = true with StdinOnce left false - without
        // it, reads on the container's stdin are EOF, the feeder exits, and
        // steering (SendInput) is silently dead while the session itself
        // survives on the holder. Allocating stdin also matches the Docker
        // runtime's OpenStdin, so both runtimes hand the entrypoint the same
        // contract.
        Stdin = true,

        // No capability in the default set is one a repository build legitimately
        // needs - CHOWN/DAC_OVERRIDE/SETUID/SETGID and the rest are what the base
        // image's own USER already sidesteps by not being root in the first place.
        SecurityContext = new V1SecurityContext
        {
            AllowPrivilegeEscalation = false,
            Capabilities = new V1Capabilities { Drop = ["ALL"] }
        }
    };

    /// <summary>
    /// Whether a failed launch says something about the cluster rather than about the work.
    /// </summary>
    /// <param name="exception">The exception the launch failed with.</param>
    /// <returns><see langword="true"/> when the work should stay scheduled and be tried again.</returns>
    /// <remarks>
    /// Deliberately narrow: a rejection the work itself caused - a Job specification the API server
    /// will not accept whatever happens - must still fail loudly, or it retries forever and the
    /// reason never surfaces anywhere a person looks. Everything listed here resolves on its own or
    /// with a configuration change somewhere else, and none of it is a statement about the work.
    /// </remarks>
    internal static bool IsAboutTheCluster(Exception exception) => exception switch
    {
        HttpOperationException http => http.Response?.StatusCode is
            HttpStatusCode.Unauthorized or
            HttpStatusCode.Forbidden or
            HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests or
            HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout,
        HttpRequestException => true,
        TaskCanceledException => true,
        _ => false
    };

    /// <inheritdoc/>
    public Task Purge(AgentSessionId session, CancellationToken cancellationToken = default) =>
        DeleteWorker(session, purge: true, reportOutcome: false, cancellationToken);

    /// <inheritdoc/>
    public async Task<WorkerPurgeOutcome> PurgeWithOutcome(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WorkerPurgeOutcome outcome;
        try
        {
            outcome = await DeleteWorker(session, purge: true, reportOutcome: true, cancellationToken);
        }
        catch (Exception)
        {
            outcome = WorkerPurgeOutcome.Failed;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (outcome == WorkerPurgeOutcome.Failed)
        {
            logger.CouldNotPurgeWorker(session);
        }
        return outcome;
    }

    /// <inheritdoc/>
    public async Task<bool?> IsAlive(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        using var client = _clients.Create();
        try
        {
            var job = await client.BatchV1.ReadNamespacedJobAsync(
                DockerWorkerRuntime.NameFor(session),
                options.Value.KubernetesNamespace,
                cancellationToken: cancellationToken);

            return Aliveness(job);
        }
        catch (HttpOperationException exception) when (exception.Response.StatusCode == HttpStatusCode.NotFound)
        {
            // The job is gone. Kubernetes deletes a job's own record once its TTL expires, so this
            // is the ordinary shape of "that worker no longer exists" rather than an error.
            return false;
        }
        catch (Exception exception)
        {
            // Anything else is the API being unreachable or unhappy, which says nothing about the
            // worker. Reporting "gone" here would fail healthy work whenever the cluster hiccups.
            logger.CouldNotReadWorkerState(exception, session);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<WorkerPresence> GetPresence(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var client = _clients.Create();
            var job = await client.BatchV1.ReadNamespacedJobAsync(
                DockerWorkerRuntime.NameFor(session),
                options.Value.KubernetesNamespace,
                cancellationToken: cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            return Aliveness(job) switch
            {
                true => WorkerPresence.Running,
                false => WorkerPresence.Exited,
                null => WorkerPresence.Unknown
            };
        }
        catch (HttpOperationException exception) when (exception.Response?.StatusCode == HttpStatusCode.NotFound)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return WorkerPresence.Absent;
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.CouldNotReadWorkerState(null, session);
            return WorkerPresence.Unknown;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A pod stuck in <c>Pending</c> - most commonly <c>ContainerCreating</c> behind a mount that
    /// never completes - is indistinguishable from ordinary scheduling delay in every other signal
    /// this runtime exposes: <see cref="IsAlive"/> reads the Job's counters, which say exactly the
    /// same thing for "about to start" and "stuck starting". This asks the pod itself.
    /// </remarks>
    public async Task<bool?> HasStarted(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        using var client = _clients.Create();
        try
        {
            var pods = await client.CoreV1.ListNamespacedPodAsync(
                options.Value.KubernetesNamespace,
                labelSelector: $"job-name={DockerWorkerRuntime.NameFor(session)}",
                cancellationToken: cancellationToken);
            return Started(pods.Items.FirstOrDefault());
        }
        catch (Exception exception)
        {
            // The API being unreachable says nothing about the worker - refuse to guess.
            logger.CouldNotReadWorkerState(exception, session);
            return null;
        }
    }

    /// <inheritdoc/>
    public Task Stop(AgentSessionId session, CancellationToken cancellationToken = default) =>
        DeleteWorker(session, purge: false, reportOutcome: false, cancellationToken);

    /// <inheritdoc/>
    public async Task<WorkerFencedStopOutcome> StopFenced(AgentSessionId session, WorkerAttemptFence fence, CancellationToken cancellationToken = default)
    {
        WorkerAttemptFence.Validate(fence);
        cancellationToken.ThrowIfCancellationRequested();
        using var client = _clients.Create();
        var jobs = new KubernetesWorkerJobs(client, options.Value.KubernetesNamespace, logger);
        var name = DockerWorkerRuntime.NameFor(session);
        if (await jobs.Read(name, cancellationToken) is not { } observed)
        {
            return WorkerFencedStopOutcome.AlreadyGone;
        }

        var worker = observed.Spec?.Template?.Spec?.Containers?.FirstOrDefault(container => container.Name == WorkerContainerName);
        var stamp = worker?.Env?.FirstOrDefault(variable => variable.Name == fence.StampVariable)?.Value;
        if (!fence.Releases(stamp))
        {
            logger.LeftWorkerOfAnotherAttempt(name, session);
            return WorkerFencedStopOutcome.HeldByAnotherAttempt;
        }

        if (string.IsNullOrEmpty(observed.Metadata?.Uid))
        {
            logger.SkippedWorkerDeletion(name, session);
            return WorkerFencedStopOutcome.Failed;
        }

        if (await jobs.Delete(observed, "Foreground", matchResourceVersion: false, cancellationToken) == WorkerPurgeOutcome.Removed)
        {
            logger.StoppedWorkerContainer(session);
            return WorkerFencedStopOutcome.Removed;
        }

        // With the UID confirmed, a failed delete means a 409: the observed Job was replaced.
        return WorkerFencedStopOutcome.AlreadyGone;
    }

    async Task<WorkerPurgeOutcome> DeleteWorker(AgentSessionId session, bool purge, bool reportOutcome, CancellationToken cancellationToken)
    {
        using var client = _clients.Create();
        var jobs = new KubernetesWorkerJobs(client, options.Value.KubernetesNamespace, logger);
        var name = DockerWorkerRuntime.NameFor(session);
        try
        {
            if (await jobs.Read(name, cancellationToken) is not { } observed)
            {
                return WorkerPurgeOutcome.NothingToRemove;
            }

            var deletion = await jobs.Delete(observed, purge ? "Background" : "Foreground", matchResourceVersion: false, cancellationToken);
            if (deletion == WorkerPurgeOutcome.Failed)
            {
                logger.SkippedWorkerDeletion(name, session);
                return deletion;
            }

            if (!purge)
            {
                logger.StoppedWorkerContainer(session);
                return deletion;
            }

            var release = await jobs.Release(observed, cancellationToken, reportOutcome);
            LogPurge(name, session, release, reportOutcome);
            return release == WorkerPurgeOutcome.NothingToRemove ? deletion : release;
        }
        catch (Exception exception) when (!reportOutcome)
        {
            logger.CouldNotStopWorker(exception, session);
            return WorkerPurgeOutcome.Failed;
        }
    }

    void LogPurge(string name, AgentSessionId session, WorkerPurgeOutcome release, bool reportOutcome)
    {
        if (!reportOutcome || release != WorkerPurgeOutcome.Failed)
        {
            logger.PurgedWorkerLeftovers(name, session);
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> StreamLogs(AgentSessionId session, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var client = _clients.Create();
        await foreach (var line in KubernetesWorkerLogs.Read(client, options.Value.KubernetesNamespace, DockerWorkerRuntime.NameFor(session), cancellationToken))
        {
            yield return line;
        }
    }

    /// <inheritdoc/>
    public async Task SendInput(AgentSessionId session, string text, CancellationToken cancellationToken = default)
    {
        using var client = _clients.Create();
        var pods = await client.CoreV1.ListNamespacedPodAsync(
            options.Value.KubernetesNamespace,
            labelSelector: $"job-name={DockerWorkerRuntime.NameFor(session)}",
            cancellationToken: cancellationToken);
        var pod = pods.Items.FirstOrDefault();
        if (pod is null)
        {
            return;
        }

        using var webSocket = await client.WebSocketNamespacedPodAttachAsync(
            pod.Metadata.Name,
            options.Value.KubernetesNamespace,
            container: WorkerContainerName,
            stderr: false,
            stdin: true,
            stdout: false,
            cancellationToken: cancellationToken);

        // Channel-framed attach protocol: the first byte selects the stream - 0 is stdin.
        var payload = System.Text.Encoding.UTF8.GetBytes($"{text}\n");
        var framed = new byte[payload.Length + 1];
        payload.CopyTo(framed, 1);
        await webSocket.SendAsync(framed, System.Net.WebSockets.WebSocketMessageType.Binary, true, cancellationToken);
        await webSocket.CloseAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, "done", cancellationToken);
    }

    static Dictionary<string, string> BuildMountedFiles(WorkerJob job)
    {
        var files = WorkerFilePayload.Build(
            job,
            () => new ArgumentException("A worker configuration filename is invalid or reserved.", nameof(job)),
            forKubernetesSecret: true);
        files.Add(WorkerSecrets.ReadyFileName, string.Empty);
        return files;
    }

    static long DeadlineSeconds(TimeSpan? jobDeadline, TimeSpan? workerDeadline)
    {
        var deadline = jobDeadline is { TotalSeconds: > 0 } ? jobDeadline : workerDeadline;
        return deadline is { TotalSeconds: > 0 } positive ? (long)Math.Ceiling(positive.TotalSeconds) : DefaultDeadlineSeconds;
    }

    V1Job BuildConfiguredJobSpecification(WorkerJob job, string secretName) => BuildJobSpecificationFromParameters(job, new JobSpecificationParameters
    {
        SecretName = secretName,
        RepositoryCachePath = options.Value.RepositoryCachePath,
        RepositoryCacheClaimName = options.Value.RepositoryCacheClaimName,
        RepositoryCacheEnvironmentVariable = options.Value.RepositoryCacheEnvironmentVariable,
        ImagePullSecretName = options.Value.ImagePullSecretName,
        NodePoolWorkload = options.Value.NodePoolWorkload,
        Resources = options.Value.ResourcesFor(job.Size),
        Scratch = new WorkerScratch(options.Value.ScratchStorageClassName, options.Value.ScratchSize),
        WorkerDeadline = options.Value.WorkerDeadline,
        PriorityClassName = options.Value.PriorityClassName
    });

    async Task<WorkerLaunchOutcome> Launch(WorkerJob job, Dictionary<string, string> files, CancellationToken cancellationToken)
    {
        using var client = _clients.Create();
        var jobs = new KubernetesWorkerJobs(client, options.Value.KubernetesNamespace, logger);
        var name = DockerWorkerRuntime.NameFor(job.Session);
        var observed = await jobs.Read(name, cancellationToken);
        if (observed is not null && await ClearPreviousAttempt(jobs, observed, job.Session, cancellationToken) is { } blocked)
        {
            return blocked;
        }

        if (job.Size == WorkerSize.Heavy && options.Value.MaximumHeavyWorkers is { } cap)
        {
            var unfinished = await jobs.CountUnfinishedWorkers("heavy", name, cancellationToken);
            if (unfinished >= cap)
            {
                logger.HeavyWorkerCapReached(cap, unfinished, job.Session);
                return WorkerLaunchOutcome.RefusedByCluster;
            }
        }

        // The stable Job name is the cluster-wide reservation. Suspend it until its unique Secret
        // exists. Creating the Secret with its owner already set avoids an unowned adoption window.
        var attempt = new KubernetesWorkerLaunchAttempt(jobs);
        var pending = BuildConfiguredJobSpecification(job, attempt.SecretName);
        var outcome = await attempt.Start(pending, files, cancellationToken);
        if (outcome == WorkerLaunchOutcome.Started)
        {
            logger.CreatedKubernetesJob(name, job.Session);
        }
        return outcome;
    }

    async Task<WorkerLaunchOutcome?> ClearPreviousAttempt(KubernetesWorkerJobs jobs, V1Job observed, AgentSessionId session, CancellationToken cancellationToken)
    {
        if (observed.Metadata?.DeletionTimestamp is { } deleting)
        {
            var terminatingFor = DateTime.UtcNow - deleting.ToUniversalTime();
            if (terminatingFor < options.Value.StuckWorkerGrace)
            {
                return WorkerLaunchOutcome.StillGoingAway;
            }

            logger.ReleasingStuckWorkerJob(observed.Metadata.Name, session, terminatingFor);
            await jobs.Release(observed, cancellationToken);
            return null;
        }

        var reservation = KubernetesWorkerLaunchAttempt.IsReservation(observed);
        if (!(reservation ? ReservationHasExpired(observed) : Aliveness(observed) == false))
        {
            return KubernetesWorkerLaunchAttempt.Blocked(observed);
        }

        return await jobs.TryDelete(observed, "Foreground", matchResourceVersion: true, cancellationToken)
            ? null
            : KubernetesWorkerLaunchAttempt.Blocked(await jobs.Read(observed.Metadata.Name, cancellationToken));
    }

    bool ReservationHasExpired(V1Job observed) =>
        observed.Metadata?.CreationTimestamp is { } created &&
        DateTime.UtcNow - created.ToUniversalTime() >= options.Value.StuckWorkerGrace;

    sealed record JobSpecificationParameters
    {
        internal string? SecretName { get; init; }
        internal string? RepositoryCachePath { get; init; }
        internal string? RepositoryCacheClaimName { get; init; }
        internal string? RepositoryCacheEnvironmentVariable { get; init; }
        internal string? ImagePullSecretName { get; init; }
        internal string? NodePoolWorkload { get; init; }
        internal WorkerResources? Resources { get; init; }
        internal WorkerScratch? Scratch { get; init; }
        internal TimeSpan? WorkerDeadline { get; init; }
        internal string? PriorityClassName { get; init; }
    }

    sealed record SpecificationInputs
    {
        internal required string SecretName { get; init; }
        internal required KubernetesWorkerCacheVolumes Cache { get; init; }
        internal string? CacheVariable { get; init; }
        internal string? ImagePullSecret { get; init; }
        internal string? NodePoolWorkload { get; init; }
        internal string? PriorityClassName { get; init; }
        internal required WorkerResources Resources { get; init; }
        internal required WorkerScratch Workspace { get; init; }
    }
}
