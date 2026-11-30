// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using k8s.Autorest;
using k8s.Models;

namespace Cratis.AI.Workers;

/// <summary>Reserves the session Job and delivers that attempt's files before activation.</summary>
/// <param name="jobs">The namespace-scoped Job operations.</param>
internal sealed class KubernetesWorkerLaunchAttempt(KubernetesWorkerJobs jobs)
{
    const string SecretAnnotation = "cratis.io/worker-launch-secret";

    /// <summary>Gets the unique Secret name for this attempt.</summary>
    internal string SecretName { get; } = $"worker-files-{Guid.NewGuid():N}";

    /// <summary>Determines whether the observed Job is an in-progress launch reservation.</summary>
    /// <param name="job">The Job to inspect, if present.</param>
    /// <returns>Whether the Job is a reservation.</returns>
    internal static bool IsReservation(V1Job? job) =>
        job?.Spec?.Suspend == true && job.Metadata?.DeletionTimestamp is null &&
        job.Metadata?.Annotations?.ContainsKey(SecretAnnotation) == true;

    /// <summary>Classifies what currently blocks a competing launch.</summary>
    /// <param name="job">The currently observed Job, if present.</param>
    /// <returns>The competing launch outcome.</returns>
    internal static WorkerLaunchOutcome Blocked(V1Job? job) =>
        job?.Metadata?.DeletionTimestamp is null && !IsReservation(job) && KubernetesWorkerRuntime.Aliveness(job) == true
            ? WorkerLaunchOutcome.AlreadyRunning
            : WorkerLaunchOutcome.StillGoingAway;

    /// <summary>Creates the reservation, delivers its files, and activates it.</summary>
    /// <param name="pending">The Job specification referencing this attempt's Secret.</param>
    /// <param name="files">The validated worker files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The launch outcome.</returns>
    internal async Task<WorkerLaunchOutcome> Start(V1Job pending, Dictionary<string, string> files, CancellationToken cancellationToken)
    {
        pending.Metadata.Annotations = new Dictionary<string, string> { [SecretAnnotation] = SecretName };
        pending.Spec.Suspend = true;
        var name = pending.Metadata.Name;
        V1Job reservation;
        try
        {
            reservation = await Reserve(pending, cancellationToken);
        }
        catch (HttpOperationException exception) when (exception.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return Blocked(await jobs.Read(name, cancellationToken));
        }

        if (reservation.Metadata?.Uid is not { Length: > 0 } uid)
        {
            return WorkerLaunchOutcome.RefusedByCluster;
        }

        // If file delivery fails or its response is lost, leave the Job suspended. A later
        // dispatch may remove that exact stale reservation; the Job owns any Secret that arrived.
        await CreateSecret(name, uid, files, cancellationToken);
        return await Activate(name, uid, cancellationToken);
    }

    static bool IsActivated(V1Job? job, string uid) =>
        job?.Metadata?.Uid == uid && job.Metadata.DeletionTimestamp is null && job.Spec?.Suspend == false;

    static bool IsPatchRace(Exception exception) => exception is HttpOperationException
    {
        Response.StatusCode: HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound
    };

    bool IsThisReservation(V1Job? job) => IsReservation(job) && job!.Metadata.Annotations[SecretAnnotation] == SecretName;

    async Task<V1Job> Reserve(V1Job pending, CancellationToken cancellationToken)
    {
        try
        {
            return await jobs.Create(pending, cancellationToken);
        }
        catch (Exception exception) when (KubernetesWorkerRuntime.IsAboutTheCluster(exception) && !cancellationToken.IsCancellationRequested)
        {
            var current = await jobs.Read(pending.Metadata.Name, cancellationToken);
            if (IsThisReservation(current))
            {
                return current!;
            }
            throw;
        }
    }

    Task<V1Secret> CreateSecret(string name, string uid, Dictionary<string, string> files, CancellationToken cancellationToken) => jobs.CreateSecret(
        new V1Secret
        {
            Metadata = new V1ObjectMeta
            {
                Name = SecretName,
                Labels = KubernetesWorkerRuntime.ManagedByCratisAI,
                OwnerReferences = [new V1OwnerReference { ApiVersion = "batch/v1", Kind = "Job", Name = name, Uid = uid }]
            },
            Type = "Opaque",
            StringData = files
        },
        cancellationToken);

    async Task<WorkerLaunchOutcome> Activate(string name, string uid, CancellationToken cancellationToken)
    {
        var observed = await jobs.Read(name, cancellationToken);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (observed?.Metadata?.Uid != uid || !IsThisReservation(observed))
            {
                return Blocked(observed);
            }

            try
            {
                return await jobs.TryActivate(observed, cancellationToken)
                    ? WorkerLaunchOutcome.Started
                    : WorkerLaunchOutcome.RefusedByCluster;
            }
            catch (Exception exception) when (KubernetesWorkerRuntime.IsAboutTheCluster(exception) || IsPatchRace(exception))
            {
                // A lost patch response can mean the Job is already running. Never roll back by name.
                observed = await jobs.Read(name, cancellationToken);
                if (IsActivated(observed, uid))
                {
                    return WorkerLaunchOutcome.Started;
                }
                if (!IsPatchRace(exception))
                {
                    throw;
                }
            }
        }
        return Blocked(observed);
    }
}
