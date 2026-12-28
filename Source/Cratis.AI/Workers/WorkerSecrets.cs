// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;

namespace Cratis.AI.Workers;

/// <summary>
/// The contract for how credentials reach a worker container - as a file the entrypoint sources,
/// never as environment variables on the container specification. Ported from Direct's
/// <c>Work.Workers.WorkerSecrets</c> (plan Section 5.6).
/// </summary>
/// <remarks>
/// <para>
/// Anything on the container specification is readable by whoever can read the specification:
/// <c>kubectl get job -o yaml</c> in the worker namespace, or <c>docker inspect</c> on the host.
/// It also outlives the container, because the specification does. Both runtimes therefore deliver
/// secrets out of band - Kubernetes through a <c>Secret</c> an init container copies to an in-memory
/// volume, Docker through a tmpfs file copied in after the container starts - and both land on
/// exactly this contract, so the entrypoint has one code path rather than one per runtime.
/// </para>
/// <para>
/// Both volumes are writable by the worker on purpose: the entrypoint deletes the file once it has
/// loaded it, because the agent it starts next runs as the same user and could otherwise read it.
/// </para>
/// </remarks>
public static class WorkerSecrets
{
    /// <summary>
    /// The directory secrets are delivered into inside the container.
    /// </summary>
    /// <remarks>
    /// Renamed from Direct's original <c>/run/direct-secrets</c> to be product-neutral - safe to do
    /// because <c>entrypoint.sh</c> never hard-codes this path, it only reads whatever path
    /// <see cref="PathVariableName"/> and <c>WorkerPromptFile.PathVariableName</c> point it at.
    /// </remarks>
    public const string Directory = "/run/agent-secrets";

    /// <summary>
    /// The name of the file carrying the secrets, as shell assignments.
    /// </summary>
    public const string FileName = "secrets.env";

    /// <summary>
    /// The name of the marker written once the secrets file is complete.
    /// </summary>
    /// <remarks>
    /// The Docker runtime copies the file in after the container has started, so the entrypoint can
    /// observe a partially extracted file. The marker is written last and is what the entrypoint
    /// actually waits for - the secrets file existing is not proof that it is complete.
    /// </remarks>
    public const string ReadyFileName = "secrets.ready";

    /// <summary>
    /// The private staging name, renamed only after the marker has its final permissions.
    /// </summary>
    public const string PendingReadyFileName = ".secrets.ready";

    /// <summary>
    /// The staging marker path on the same tmpfs, allowing atomic publication of readiness.
    /// </summary>
    public const string PendingReadyPath = $"{Directory}/{PendingReadyFileName}";

    /// <summary>
    /// The full path of the secrets file inside the container.
    /// </summary>
    public const string Path = $"{Directory}/{FileName}";

    /// <summary>
    /// The full path of the readiness marker inside the container.
    /// </summary>
    public const string ReadyPath = $"{Directory}/{ReadyFileName}";

    /// <summary>
    /// The environment variable naming the secrets file for the entrypoint. It carries a path, not a
    /// credential, so it is safe on the container specification. Kept as <c>DIRECT_SECRETS_FILE</c>
    /// - the literal name <c>entrypoint.sh</c> reads today; see decision 0010 for why the harness's
    /// env-var contract was deliberately not renamed in the same move as the images themselves.
    /// </summary>
    public const string PathVariableName = "DIRECT_SECRETS_FILE";

    /// <summary>
    /// The Docker-only entrypoint switch requiring secure, complete delivery before agent startup.
    /// Kubernetes delivers from an init container, which has to succeed before the worker starts.
    /// </summary>
    public const string RequiredVariableName = "CRATIS_WORKER_REQUIRE_SECRETS";

    /// <summary>
    /// The root-owned Docker readiness mount; the worker cannot publish its own readiness.
    /// </summary>
    public const string DockerReadyDirectory = "/run/agent-secrets-ready";

    /// <summary>
    /// The Docker commit marker, readable by the worker but writable only by root.
    /// </summary>
    public const string DockerReadyPath = $"{DockerReadyDirectory}/{ReadyFileName}";

    /// <summary>
    /// The root-owned staging marker for atomic Docker readiness publication.
    /// </summary>
    public const string DockerPendingReadyPath = $"{DockerReadyDirectory}/{PendingReadyFileName}";

    /// <summary>
    /// Renders secrets as a POSIX shell script the entrypoint sources.
    /// </summary>
    /// <param name="secrets">The secrets to render, keyed by environment variable name.</param>
    /// <returns>The file content.</returns>
    /// <exception cref="InvalidWorkerSecretName">Thrown when a name is not a usable shell variable name.</exception>
    /// <exception cref="ArgumentException">A name is reserved for worker runtime configuration.</exception>
    /// <remarks>
    /// Values are single quoted with the only escape a single-quoted shell string has - ending the
    /// quote, emitting an escaped quote, and reopening it. That keeps multi-line values intact, which
    /// matters because a kubeconfig is YAML, and it means no value can terminate its own assignment
    /// and be read as script by the shell that sources the file.
    /// </remarks>
    public static string Render(IReadOnlyDictionary<string, string> secrets)
    {
        ValidateNames(secrets);
        var builder = new StringBuilder();
        builder.Append("# Generated by Cratis.AI - sourced by the worker entrypoint.\n");
        foreach (var (name, value) in secrets.OrderBy(secret => secret.Key, StringComparer.Ordinal))
        {
            builder.Append(name).Append("='").Append(value.Replace("'", "'\\''")).Append("'\n");
        }

        return builder.ToString();
    }

    /// <summary>Refuses secret keys that overlap runtime-owned or execution environment names.</summary>
    /// <param name="secrets">The job's secret assignments.</param>
    /// <param name="cacheVariable">The configured cache environment name.</param>
    /// <exception cref="InvalidWorkerSecretName">A key is not a shell variable name.</exception>
    /// <exception cref="ArgumentException">A key is reserved by the runtime.</exception>
    internal static void ValidateNames(IReadOnlyDictionary<string, string> secrets, string? cacheVariable = null)
    {
        foreach (var name in secrets.Keys)
        {
            ThrowIfNotAUsableName(name);
            if (DockerWorkerRuntime.IsReservedEnvironmentVariable(name, cacheVariable))
            {
                throw new ArgumentException($"'{name}' is reserved for worker runtime configuration and cannot be used as a worker secret.", nameof(secrets));
            }
        }
    }

    static void ThrowIfNotAUsableName(string name)
    {
        if (name.Length == 0 || (!char.IsAsciiLetter(name[0]) && name[0] != '_'))
        {
            throw new InvalidWorkerSecretName(name);
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                throw new InvalidWorkerSecretName(name);
            }
        }
    }
}

/// <summary>
/// Exception that gets thrown when a secret is named something the shell cannot assign to.
/// </summary>
/// <param name="name">The offending name.</param>
public class InvalidWorkerSecretName(string name)
    : Exception($"'{name}' is not a usable environment variable name for a worker secret.");
