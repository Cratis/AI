// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Monads;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Workers;

/// <summary>
/// Selects and verifies a public package seed provisioned by the Docker host operator.
/// </summary>
/// <param name="client">The Docker client used for the launch.</param>
/// <param name="job">The requested worker job.</param>
/// <param name="logger">The worker runtime logger.</param>
internal sealed class DockerPublicPackageSeed(IDockerClient client, WorkerJob job, ILogger logger)
{
    const string Label = "io.cratis.ai.public-package-seed.v1";
    const string Local = "local";
    static readonly TimeSpan _inspectionTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Identifies why a seed was unavailable without exposing daemon or configuration values.</summary>
    internal enum Rejection
    {
        /// <summary>The configured generation is not a canonical, nonzero GUID.</summary>
        InvalidGeneration,

        /// <summary>The daemon could not find the named volume.</summary>
        Missing,

        /// <summary>The volume metadata did not confirm enrollment.</summary>
        InvalidMetadata,

        /// <summary>Inspection failed before the volume could be verified.</summary>
        InspectionFailed,

        /// <summary>Inspection did not complete within the allowed time.</summary>
        InspectionTimedOut,
    }

    /// <summary>Adds the seed mount only if the job is eligible and the daemon confirms enrollment.</summary>
    /// <param name="hostConfig">The outgoing Docker host configuration.</param>
    /// <param name="hostPrepared">Whether the launch uses a host-prepared workspace.</param>
    /// <param name="generation">The operator-configured seed generation.</param>
    /// <param name="cancellationToken">The launch cancellation token.</param>
    /// <returns>The generation if attached; otherwise none.</returns>
    internal async Task<Option<Guid>> AttachIfAvailable(HostConfig hostConfig, bool hostPrepared, string? generation, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(generation) || !CanAttach(hostConfig, hostPrepared)) return Option<Guid>.None();
        if (!TryParseGeneration(generation, out var id))
        {
            logger.PublicPackageSeedUnavailable(job.Session, Rejection.InvalidGeneration);
            return Option<Guid>.None();
        }

        if (!await IsAvailable(id, cancellationToken)) return Option<Guid>.None();

        hostConfig.Mounts = [.. hostConfig.Mounts ?? [], BuildMount(id)];
        return id;
    }

    /// <summary>Rechecks an attached seed after Docker creates the container and before it starts.</summary>
    /// <param name="attached">The generation if a seed mount was attached.</param>
    /// <param name="cancellationToken">The launch cancellation token.</param>
    /// <returns>A task that completes after confirmation, or immediately if nothing was attached.</returns>
    /// <exception cref="DockerWorkerLaunchFailed">Docker could not confirm the attached seed.</exception>
    internal async Task ConfirmAttached(Option<Guid> attached, CancellationToken cancellationToken)
    {
        // A named mount may autocreate a missing volume. Confirm enrollment before starting the worker.
        if (attached.TryGetValue(out var generation) && !await IsAvailable(generation, cancellationToken))
        {
            throw new DockerWorkerLaunchFailed();
        }
    }

    static bool IsExcludedMode(string key) =>
        key.Equals("DIRECT_REPOSITORY_CHECKOUTS", StringComparison.OrdinalIgnoreCase) ||
        key.Equals(HostWorkspace.ModeVariable, StringComparison.OrdinalIgnoreCase);

    static bool TryParseGeneration(string value, out Guid id) =>
        Guid.TryParseExact(value, "N", out id) && id != Guid.Empty && value == id.ToString("N");

    static string VolumeName(Guid generation) => $"cratis-ai-public-package-seed-{generation:N}";

    // A timed-out daemon call keeps running; observe its eventual fault so it is never left unobserved.
    static void ObserveLateFault(Task? inspection)
    {
        if (inspection is { IsCompleted: false })
        {
            _ = inspection.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    static bool Matches(VolumeResponse? volume, Guid generation)
    {
        var label = generation.ToString("N");
        return volume is { ClusterVolume: null, Options: null or { Count: 0 } } &&
            string.Equals(volume.Driver, Local, StringComparison.Ordinal) &&
            string.Equals(volume.Scope, Local, StringComparison.Ordinal) &&
            volume.Name == VolumeName(generation) &&
            volume.Labels?.Any(pair => pair.Key == Label && pair.Value == label) == true;
    }

    static Mount BuildMount(Guid generation) => new()
    {
        Type = "volume",
        Source = VolumeName(generation),
        Target = "/run/cratis-package-seed",
        ReadOnly = true,

        // No labels: a daemon autocreation must not pass the post-Create inspection.
        VolumeOptions = new() { NoCopy = true, DriverConfig = new() { Name = Local } }
    };

    bool CanAttach(HostConfig hostConfig, bool hostPrepared) =>
        !hostPrepared && hostConfig.Binds is not { Count: > 0 } && !job.EnvironmentVariables.Keys.Any(IsExcludedMode);

    async Task<bool> IsAvailable(Guid generation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var inspection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        inspection.CancelAfter(_inspectionTimeout);

        Rejection reason;
        Task<VolumeResponse>? pending = null;
        try
        {
            pending = client.Volumes.InspectAsync(VolumeName(generation), inspection.Token);
            var volume = await pending.WaitAsync(inspection.Token);
            inspection.Token.ThrowIfCancellationRequested();
            if (Matches(volume, generation)) return true;
            reason = Rejection.InvalidMetadata;
        }
        catch (Exception exception)
        {
            // Any failure other than caller cancellation leaves the seed unconfirmed: launch cold, or abort after create.
            ObserveLateFault(pending);
            cancellationToken.ThrowIfCancellationRequested();
            reason = inspection.IsCancellationRequested || exception is TimeoutException
                ? Rejection.InspectionTimedOut
                : exception is DockerApiException { StatusCode: HttpStatusCode.NotFound }
                    ? Rejection.Missing
                    : Rejection.InspectionFailed;
        }

        logger.PublicPackageSeedUnavailable(job.Session, reason);
        return false;
    }
}
