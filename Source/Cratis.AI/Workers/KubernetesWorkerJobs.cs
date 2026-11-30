// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json;
using k8s;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Workers;

/// <summary>Performs namespace-scoped Job operations with conditional mutations.</summary>
/// <param name="client">The cluster connection.</param>
/// <param name="workerNamespace">The namespace containing the workers.</param>
/// <param name="logger">The worker runtime logger.</param>
internal sealed class KubernetesWorkerJobs(IKubernetes client, string workerNamespace, ILogger<KubernetesWorkerRuntime> logger)
{
    /// <summary>Reads the Job currently holding the session name.</summary>
    /// <param name="name">The session Job name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current Job, or <see langword="null"/> when absent.</returns>
    internal async Task<V1Job?> Read(string name, CancellationToken cancellationToken)
    {
        try
        {
            return await client.BatchV1.ReadNamespacedJobAsync(name, workerNamespace, cancellationToken: cancellationToken);
        }
        catch (HttpOperationException exception) when (exception.Response?.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>Attempts to reserve a Job name.</summary>
    /// <param name="job">The Job reservation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Job returned by the API.</returns>
    internal Task<V1Job> Create(V1Job job, CancellationToken cancellationToken) =>
        client.BatchV1.CreateNamespacedJobAsync(job, workerNamespace, cancellationToken: cancellationToken);

    /// <summary>Creates the files belonging to a Job reservation.</summary>
    /// <param name="secret">The files and Job ownership information.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Secret returned by the API.</returns>
    internal Task<V1Secret> CreateSecret(V1Secret secret, CancellationToken cancellationToken) =>
        client.CoreV1.CreateNamespacedSecretAsync(secret, workerNamespace, cancellationToken: cancellationToken);

    /// <summary>Requests deletion only against the observed UID and, optionally, its resource version.</summary>
    /// <param name="job">The observed Job.</param>
    /// <param name="propagation">The dependent deletion policy.</param>
    /// <param name="matchResourceVersion">Whether deletion depends on the Job remaining at the observed revision.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the targeted Job was deleted or already absent.</returns>
    internal async Task<bool> TryDelete(V1Job job, string propagation, bool matchResourceVersion, CancellationToken cancellationToken)
    {
        if (job.Metadata is not { Uid.Length: > 0 } identity)
        {
            return false;
        }

        var resourceVersion = matchResourceVersion ? identity.ResourceVersion : null;
        if (matchResourceVersion && string.IsNullOrEmpty(resourceVersion))
        {
            return false;
        }

        try
        {
            await client.BatchV1.DeleteNamespacedJobAsync(
                identity.Name,
                workerNamespace,
                body: new V1DeleteOptions { Preconditions = new V1Preconditions { Uid = identity.Uid, ResourceVersion = resourceVersion } },
                propagationPolicy: propagation,
                cancellationToken: cancellationToken);
            return true;
        }
        catch (HttpOperationException exception) when (exception.Response?.StatusCode == HttpStatusCode.NotFound)
        {
            return true;
        }
        catch (HttpOperationException exception) when (exception.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    /// <summary>Unsuspends an observed reservation if it has not changed.</summary>
    /// <param name="job">The observed reservation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the Job was unsuspended.</returns>
    internal Task<bool> TryActivate(V1Job job, CancellationToken cancellationToken) =>
        TryReplace(job, "/spec/suspend", false, cancellationToken);

    /// <summary>Releases a terminating Job and its pods without touching a different incarnation.</summary>
    /// <param name="observed">The known Job incarnation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The release operation.</returns>
    internal async Task Release(V1Job observed, CancellationToken cancellationToken)
    {
        if (observed.Metadata is not { Uid.Length: > 0 } identity)
        {
            return;
        }

        try
        {
            // Kubernetes gives each Job's pods the controller UID (not just the reusable Job name).
            await client.CoreV1.DeleteCollectionNamespacedPodAsync(
                workerNamespace,
                new V1DeleteOptions { GracePeriodSeconds = 0 },
                gracePeriodSeconds: 0,
                labelSelector: $"controller-uid={identity.Uid}",
                cancellationToken: cancellationToken);
        }
        catch (Exception exception)
        {
            logger.CouldNotRemoveWorkerPods(exception, identity.Name);
        }

        try
        {
            var latest = await Read(identity.Name, cancellationToken);
            if (latest?.Metadata?.Uid == identity.Uid && latest.Metadata.DeletionTimestamp is not null && latest.Metadata.Finalizers is { Count: > 0 })
            {
                await TryReplace(latest, "/metadata/finalizers", Array.Empty<string>(), cancellationToken);
            }
        }
        catch (Exception exception)
        {
            // A finalizer can clear or change between observation and patch. This pass never
            // patches a new Job or clears finalizers that were not part of its snapshot.
            logger.CouldNotReleaseWorkerJob(exception, identity.Name);
        }
    }

    async Task<bool> TryReplace<T>(V1Job job, string path, T value, CancellationToken cancellationToken)
    {
        if (job.Metadata is not { Uid.Length: > 0, ResourceVersion.Length: > 0 } identity)
        {
            return false;
        }

        var patch = JsonSerializer.Serialize(new object[]
        {
            new { op = "test", path = "/metadata/uid", value = identity.Uid },
            new { op = "test", path = "/metadata/resourceVersion", value = identity.ResourceVersion },
            new { op = "replace", path, value }
        });
        await client.BatchV1.PatchNamespacedJobAsync(
            new V1Patch(patch, V1Patch.PatchType.JsonPatch), identity.Name, workerNamespace, cancellationToken: cancellationToken);
        return true;
    }
}
