// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers;

/// <summary>
/// Hands a worker its credentials on memory it can erase, instead of on the mounted <c>Secret</c>.
/// </summary>
/// <remarks>
/// A mounted <c>Secret</c> is read-only, so the entrypoint cannot delete the credentials file after
/// loading it, and the agent runs as the same user the file is readable by. The <c>Secret</c> is
/// therefore mounted in an init container only, which copies its files to an in-memory volume. The
/// worker mounts that volume, and the entrypoint removes the credentials before it starts the agent.
/// </remarks>
internal static class KubernetesWorkerSecretDelivery
{
    /// <summary>The name of the volume the <c>Secret</c> backs.</summary>
    internal const string SourceVolumeName = "agent-secrets";

    /// <summary>The name of the in-memory volume the worker reads and erases.</summary>
    internal const string DeliveryVolumeName = "agent-secrets-delivery";

    /// <summary>Where the init container, and nothing else, mounts the <c>Secret</c>.</summary>
    internal const string SourceDirectory = "/run/agent-secrets-source";

    /// <summary>The name of the init container.</summary>
    internal const string InitContainerName = "deliver-worker-secrets";

    /// <summary>The fail-closed copy program.</summary>
    /// <remarks>The keys of a mounted <c>Secret</c> are links beside a <c>..data</c> directory, so only
    /// what resolves to a file is copied. An absent credentials file fails the pod.</remarks>
    internal static readonly string Script = string.Join(
        '\n',
        "umask 077",
        """for file in "$1"/* "$1"/.[!.]*; do""",
        """    [ -f "$file" ] || continue""",
        """    cp -L "$file" "$2"/.""",
        "done",
        $"""[ -f "$2/{WorkerSecrets.FileName}" ] && [ -f "$2/{WorkerSecrets.ReadyFileName}" ]""");

    // The same ceiling the Docker runtime gives its tmpfs; a payload is at most 1 MiB.
    const string DeliveryVolumeSize = "16Mi";

    /// <summary>Builds the volume over the <c>Secret</c> and the in-memory volume it is copied to.</summary>
    /// <param name="secretName">The name of the <c>Secret</c>.</param>
    /// <returns>The volumes.</returns>
    internal static IEnumerable<V1Volume> ToVolumes(string secretName) =>
    [
        new()
        {
            Name = SourceVolumeName,

            // Root owns mounted files; the pod's FsGroup gives the init container read access (0440).
            Secret = new V1SecretVolumeSource { SecretName = secretName, DefaultMode = 288 }
        },
        new()
        {
            Name = DeliveryVolumeName,
            EmptyDir = new V1EmptyDirVolumeSource { Medium = "Memory", SizeLimit = new(DeliveryVolumeSize) }
        }
    ];

    /// <summary>Builds the worker's writable mount of the delivered files.</summary>
    /// <returns>The mount.</returns>
    internal static V1VolumeMount ToWorkerMount() => new() { Name = DeliveryVolumeName, MountPath = WorkerSecrets.Directory };

    /// <summary>Builds the non-root init container that copies the files.</summary>
    /// <param name="image">The worker image.</param>
    /// <param name="resources">
    /// The worker's own resources. Init containers run before the worker, so declaring the same ones
    /// reserves nothing more, and a namespace whose quota requires them still admits the pod.
    /// </param>
    /// <returns>The init container.</returns>
    internal static V1Container ToInitContainer(string image, WorkerResources resources) => new()
    {
        Name = InitContainerName,
        Image = image,
        Command = ["/bin/sh"],
        Args = ["-eu", "-c", Script, InitContainerName, SourceDirectory, WorkerSecrets.Directory],
        Env = [new() { Name = "PATH", Value = "/usr/bin:/bin" }, new() { Name = "LC_ALL", Value = "C" }],
        Resources = resources.ToRequirements(),
        VolumeMounts =
        [
            new() { Name = SourceVolumeName, MountPath = SourceDirectory, ReadOnlyProperty = true },
            ToWorkerMount()
        ],
        SecurityContext = new()
        {
            AllowPrivilegeEscalation = false,
            ReadOnlyRootFilesystem = true,
            Capabilities = new() { Drop = ["ALL"] }
        }
    };
}
