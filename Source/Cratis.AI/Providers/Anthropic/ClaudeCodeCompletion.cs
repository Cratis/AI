// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;
using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.LanguageModels;
using Cratis.DependencyInjection;

namespace Cratis.AI.Providers.Anthropic;

/// <summary>
/// Uses the actual Claude Code SDK protocol for subscription tokens, not a fabricated CLI identity
/// on a raw Messages request. Only one child runs at a time within Direct's memory limit; the
/// provider pipeline's deadline also bounds time waiting for that slot.
/// </summary>
/// <param name="process">The child-process boundary.</param>
[Singleton]
public sealed class ClaudeCodeCompletion(IClaudeCodeProcess process) : IClaudeCodeCompletion, IDisposable
{
    readonly SemaphoreSlim _slot = new(1, 1);

    /// <summary>Gets the vendor origin required for a guarded Claude Code launch.</summary>
    internal static Uri VendorOrigin { get; } = new("https://api.anthropic.com");

    /// <summary>Gets the host's optional guarded egress authority.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public Task<LanguageModelResult> Complete(string prompt, AIProviderApiKey credential, ModelName model, Effort effort, CancellationToken cancellationToken) =>
        CompleteFor(AIProviderType.Anthropic, prompt, credential, model, effort, null, cancellationToken);

    /// <inheritdoc/>
    public void Dispose() => _slot.Dispose();

    /// <summary>
    /// Isolates the completion from host credentials, repositories, settings, hooks and tools.
    /// </summary>
    /// <param name="directory">The disposable, empty working directory.</param>
    /// <param name="credential">The subscription token.</param>
    /// <param name="model">The configured model.</param>
    /// <param name="effort">The requested reasoning effort.</param>
    /// <returns>The isolated process configuration.</returns>
    internal static ProcessStartInfo StartInfo(string directory, AIProviderApiKey credential, ModelName model, Effort effort)
    {
        var info = new ProcessStartInfo("claude")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        info.Environment.Clear();
        info.Environment["PATH"] = Environment.GetEnvironmentVariable("PATH");
        info.Environment["HOME"] = directory;
        info.Environment["CLAUDE_CONFIG_DIR"] = Path.Combine(directory, ".claude");
        info.Environment["CLAUDE_CODE_OAUTH_TOKEN"] = Cratis.AI.Providers.Anthropic.AnthropicCredential.Normalize(credential.Value).Value;
        info.Environment["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
        string[] arguments = ["-p", "--output-format", "json", "--model", model.Value,
            "--effort", ClaudeCodeEffort.Arg(effort),
            "--max-turns", "1", "--tools", string.Empty, "--strict-mcp-config", "--mcp-config", "{\"mcpServers\":{}}",
            "--disable-slash-commands", "--no-session-persistence", "--setting-sources", string.Empty,
            "--settings", "{\"disableAllHooks\":true}"];
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        return info;
    }

    /// <summary>Runs a completion with the trusted origin binding for a provider slot.</summary>
    /// <param name="providerType">The type of the provider record the credential belongs to.</param>
    /// <param name="prompt">The prompt for Claude.</param>
    /// <param name="credential">The subscription credential sent only to the child.</param>
    /// <param name="model">The configured model.</param>
    /// <param name="effort">The requested reasoning effort.</param>
    /// <param name="slot">The credential slot resolved from the provider and tenant.</param>
    /// <param name="cancellationToken">Cancels the operation and child.</param>
    /// <returns>The completion or a refusal before launch.</returns>
    internal async Task<LanguageModelResult> CompleteFor(AIProviderType providerType, string prompt, AIProviderApiKey credential, ModelName model, Effort effort, CredentialSlot? slot, CancellationToken cancellationToken)
    {
        try
        {
            Egress?.RequireSubprocess(providerType, VendorOrigin, slot);
        }
        catch (HttpRequestException error)
        {
            return LanguageModelResult.Failure(error.Message);
        }

        await _slot.WaitAsync(cancellationToken);
        try
        {
            var directory = Directory.CreateTempSubdirectory("direct-completion-").FullName;
            try
            {
                var startInfo = StartInfo(directory, credential, model, effort);
                if (Egress is not null)
                {
                    startInfo.Environment["ANTHROPIC_BASE_URL"] = VendorOrigin.GetLeftPart(UriPartial.Authority);
                }

                var output = await process.Run(startInfo, prompt, cancellationToken);
                return ClaudeCodeResponse.Read(output, model);
            }
            catch (Win32Exception)
            {
                return LanguageModelResult.Failure("Claude Code could not start. Verify the packaged subscription-completion runtime.");
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        finally
        {
            _slot.Release();
        }
    }
}
