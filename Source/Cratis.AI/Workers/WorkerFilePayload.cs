// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>Validates and assembles the files both worker runtimes deliver.</summary>
internal static class WorkerFilePayload
{
    /// <summary>Builds a snapshot without letting a configuration file replace a runtime file.</summary>
    /// <param name="job">The worker launch request.</param>
    /// <param name="invalidConfiguration">Creates the runtime-specific refusal.</param>
    /// <param name="forKubernetesSecret">Whether to also enforce Kubernetes Secret key restrictions.</param>
    /// <returns>The files to deliver before publishing readiness.</returns>
    internal static Dictionary<string, string> Build(WorkerJob job, Func<Exception> invalidConfiguration, bool forKubernetesSecret = false)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [WorkerSecrets.FileName] = WorkerSecrets.Render(job.Secrets),
            [WorkerPromptFile.FileName] = WorkerPromptFile.Clamp(job.EnvironmentVariables.GetValueOrDefault(WorkerPromptFile.LegacyVariableName, string.Empty))
        };
        if (job.ConfigurationFiles is { } configuration)
        {
            foreach (var (name, content) in configuration)
            {
                if (!IsConfigurationName(name) || (forKubernetesSecret && name.StartsWith("..", StringComparison.Ordinal)))
                {
                    throw invalidConfiguration();
                }
                files.Add(name, content);
            }
        }
        return files;
    }

    static bool IsConfigurationName(string name) => name switch
    {
        "" or "." or ".." or WorkerSecrets.PendingReadyFileName or WorkerSecrets.FileName or WorkerSecrets.ReadyFileName or WorkerPromptFile.FileName => false,
        { Length: > 100 } => false,
        _ => name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
    };
}
