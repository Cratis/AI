// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Cratis.AI.Agents;
using Cratis.AI.Egress;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Providers.Anthropic;

/// <summary>
/// An <see cref="IChatClient"/> for a Claude subscription, built on the unmodified official Claude
/// Code CLI rather than the Messages API (which rejects a subscription's OAuth token outright). Every
/// call is one isolated CLI child in its own disposable temporary directory: history is replayed as a
/// transcript (see <see cref="ClaudeCodeTranscript"/>), any <see cref="ChatOptions.Tools"/> are exposed
/// to that one child through a fresh, per-call <see cref="ClaudeCodeMcpServer"/> so the model can call
/// them natively, and the final answer's text and usage are returned - never a fabricated
/// <see cref="FunctionCallContent"/>, because the tool loop already ran, inside the CLI, before this
/// method returns.
/// </summary>
/// <param name="process">Runs the isolated child and streams its output.</param>
/// <param name="isOriginAllowed">Checks the immutable deployment egress policy.</param>
/// <param name="credential">The revealed subscription token - passed only through the child environment, never an argument.</param>
/// <param name="modelId">The model to run every turn against.</param>
/// <param name="effort">The reasoning effort every turn runs with - <see cref="ChatOptions"/> carries no equivalent concept to read one from.</param>
public sealed class ClaudeCodeChatClient(
    IClaudeCodeStreamingProcess process,
    Func<Uri, bool> isOriginAllowed,
    AIProviderApiKey credential,
    string modelId,
    Effort effort = Effort.High) : IChatClient
{
    readonly OutboundOriginPolicy _originPolicy = new(isOriginAllowed);

    /// <summary>
    /// Gets whether generic factory preferences are normalized to vendor defaults.
    /// </summary>
    internal bool UseVendorDefaults { get; init; }

    /// <inheritdoc/>
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var update in RunTurn(messages as IReadOnlyList<ChatMessage> ?? messages.ToList(), options, cancellationToken))
        {
            yield return update;
        }
    }

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    /// <inheritdoc/>
    public void Dispose()
    {
        // Every resource this client opens (the child process, its temporary directory, the ephemeral
        // MCP listener) is scoped to a single call and already disposed before that call returns -
        // there is nothing left held across calls for this method to release.
    }

    static async Task<bool> MoveNext(IAsyncEnumerator<ChatResponseUpdate> updates, Func<bool> invocationAttempted, CancellationToken cancellationToken)
    {
        try
        {
            return await updates.MoveNextAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // RunTurnCore has stopped admission and drained concurrent requests before this check.
            if (!invocationAttempted()) throw;
            if (exception is ClaudeCodeConversationFailed failure)
            {
                failure.FunctionInvocationAttempted = true;
                throw;
            }

            throw new ClaudeCodeConversationFailed("Claude Code failed after a caller function invocation attempt; its effects are unknown and the turn must not be replayed.", functionInvocationAttempted: true);
        }
    }

    static void ValidateInitialization(ClaudeCodeStreamEvent parsed, ClaudeCodeMcpServer? server)
    {
        if (parsed.IsFailure || !IsServerConnected(parsed, server))
        {
            throw new ClaudeCodeConversationFailed("Claude Code could not connect to the invocation's tool server.");
        }
    }

    static bool IsServerConnected(ClaudeCodeStreamEvent parsed, ClaudeCodeMcpServer? server) =>
        server is null || parsed.ConnectedServers.Contains(server.ServerName);

    static void ThrowIfFailure(ClaudeCodeStreamEvent parsed, int? retriedStatus)
    {
        if (!parsed.IsFailure) return;
        throw new ClaudeCodeConversationFailed(
            retriedStatus is not null && parsed.FailureKind != ClaudeCodeFailureKind.RateLimit
                ? ClaudeCodeFailureText.For(parsed.FailureKind, parsed.FailureCode, retriedStatus)
                : parsed.FailureReason!,
            kind: parsed.FailureKind);
    }

    static ClaudeCodeStreamEvent ValidateResult(ClaudeCodeStreamEvent? result, ChatOptions? options)
    {
        if (result is null)
        {
            throw new ClaudeCodeConversationFailed("Claude Code ended without a result message. Check the configured subscription and model.");
        }

        if (result.IsFailure)
        {
            throw new ClaudeCodeConversationFailed(result.FailureReason!, kind: result.FailureKind);
        }

        if (options?.ResponseFormat is ChatResponseFormatJson && !result.HasStructuredOutput)
        {
            throw new ClaudeCodeConversationFailed("Claude Code did not return the requested schema-constrained output.");
        }

        return result;
    }

    static List<AIFunction> ToolsFor(ChatOptions? options) =>
        options?.ToolMode == ChatToolMode.None ? [] : options?.Tools?.OfType<AIFunction>().ToList() ?? [];

    static void ApplyResponseSchema(ProcessStartInfo startInfo, ChatOptions? options)
    {
        if (options?.ResponseFormat is not ChatResponseFormatJson { Schema: { } schema }) return;
        startInfo.ArgumentList.Add("--json-schema");
        startInfo.ArgumentList.Add(schema.GetRawText());
    }

    static void ApplyTurnMetadata(ChatResponseUpdate final, TurnStream stream, TurnRequest request)
    {
        if (!stream.Result!.HasStopReason && stream.StopReason is not null) final.FinishReason = stream.StopReason;
        if (request.OmittedControls.Count == 0) return;
        final.AdditionalProperties ??= [];
        final.AdditionalProperties["vendor_controlled_options"] = request.OmittedControls;
    }

    void RequireAllowedVendor()
    {
        if (!_originPolicy.IsAllowed(ClaudeCodeCompletion.VendorOrigin))
        {
            throw new ClaudeCodeConversationFailed(ClaudeCodeCompletion.OriginDeniedReason);
        }
    }

    async IAsyncEnumerable<ChatResponseUpdate> RunTurn(IReadOnlyList<ChatMessage> messages, ChatOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        RequireAllowedVendor();

        var omittedControls = UseVendorDefaults ? ClaudeCodeChatOptions.OmittedControls(options) : [];
        if (UseVendorDefaults) options = ClaudeCodeChatOptions.WithVendorDefaults(options);
        ClaudeCodeChatOptions.Validate(options);
        var invocationAttempted = 0;
        await using var updates = RunTurnCore(new(messages, options, omittedControls, () => Interlocked.Exchange(ref invocationAttempted, 1)), cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (await MoveNext(updates, () => Volatile.Read(ref invocationAttempted) != 0, cancellationToken))
        {
            yield return updates.Current;
        }
    }

    async IAsyncEnumerable<ChatResponseUpdate> RunTurnCore(TurnRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (messages, options, _, invocationStarting) = request;
        var tools = ToolsFor(options);

        // Drain tools before directory cleanup, even if cleanup fails.
        string? directory = null;
        try
        {
            var (systemPrompt, transcript) = ClaudeCodeTranscript.Build(messages, options?.Instructions);
            directory = Directory.CreateTempSubdirectory("cratis-ai-conversation-").FullName;
            await using var server = tools.Count > 0 ? new ClaudeCodeMcpServer(tools, cancellationToken: cancellationToken) { InvocationStarting = invocationStarting } : null;
            server?.Start();
            var startInfo = StartInfo(directory, credential, options?.ModelId ?? modelId, effort, systemPrompt, server);
            ApplyResponseSchema(startInfo, options);
            var stream = new TurnStream(server, options);

            await foreach (var line in process.Run(startInfo, transcript, cancellationToken))
            {
                if (!ClaudeCodeStreamEvent.TryParse(line, out var parsed))
                {
                    continue;
                }

                if (stream.Read(parsed) is { } update) yield return update;
            }

            var result = ValidateResult(stream.Result, options);
            if (stream.Fallback(result) is { } fallback) yield return fallback;

            var final = FinalUpdate(stream.ResponseId ?? result.SessionId, result, options?.ModelId);
            ApplyTurnMetadata(final, stream, request);
            yield return final;
        }
        finally
        {
            if (directory is not null) Directory.Delete(directory, recursive: true);
        }
    }

    ChatResponseUpdate FinalUpdate(string? responseId, ClaudeCodeStreamEvent result, string? requestedModel)
    {
        var update = new ChatResponseUpdate(ChatRole.Assistant, [])
        {
            ResponseId = responseId,
            ModelId = result.ModelId ?? requestedModel ?? modelId,
            FinishReason = result.FinishReason,
        };

        if (result.Usage is { } usage)
        {
            update.Contents.Add(new UsageContent(usage));
        }

        if (result.CostUsd is { } cost)
        {
            update.AdditionalProperties ??= [];
            update.AdditionalProperties["cost_usd"] = cost;
        }

        return update;
    }

    /// <summary>
    /// Isolates the conversation from host credentials, repositories, settings, hooks and every
    /// built-in tool; the only tools the model can reach are the ones named in <paramref name="server"/>,
    /// exposed exclusively through <c>--strict-mcp-config</c> and pre-approved by name so a headless
    /// run never blocks on a permission prompt nobody can answer. Never passes <c>--dangerously-skip-permissions</c>:
    /// doing so would also grant the shell and file tools this configuration otherwise removes entirely.
    /// </summary>
    /// <param name="directory">The disposable, empty working directory.</param>
    /// <param name="credential">The subscription token.</param>
    /// <param name="modelId">The model to run the turn against.</param>
    /// <param name="effort">The requested reasoning effort.</param>
    /// <param name="systemPrompt">Text to append to the default system prompt, when the caller supplied any.</param>
    /// <param name="server">The ephemeral MCP server exposing this turn's tools, when it has any.</param>
    /// <returns>The isolated process configuration.</returns>
    /// <exception cref="ClaudeCodeConversationFailed">Owner-only file creation is unavailable.</exception>
    internal static ProcessStartInfo StartInfo(string directory, AIProviderApiKey credential, string modelId, Effort effort, string? systemPrompt, ClaudeCodeMcpServer? server)
    {
        var info = new ProcessStartInfo("claude")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        info.Environment.Clear();
        info.Environment["PATH"] = Environment.GetEnvironmentVariable("PATH");
        info.Environment["HOME"] = directory;
        info.Environment["CLAUDE_CONFIG_DIR"] = Path.Combine(directory, ".claude");
        info.Environment["CLAUDE_CODE_OAUTH_TOKEN"] = AnthropicCredential.Normalize(credential).Value;
        info.Environment["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";

        var mcpConfig = server is null
            ? "{\"mcpServers\":{}}"
            : JsonSerializer.Serialize(new { mcpServers = new Dictionary<string, object> { [server.ServerName] = new { type = "http", url = server.Endpoint.ToString(), headers = new Dictionary<string, string> { ["Authorization"] = server.Authorization } } } });
        var configPath = Path.Combine(directory, "mcp.json");

        // Refuse platforms without the owner-only file creation mechanism this transport uses.
        if (OperatingSystem.IsWindows()) throw new ClaudeCodeConversationFailed("Claude Code chat currently requires Unix owner-only temporary files.");
        using (var file = new FileStream(configPath, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        }))
        {
            file.Write(System.Text.Encoding.UTF8.GetBytes(mcpConfig));
        }

        List<string> arguments =
        [
            "-p", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
            "--model", modelId,
            "--effort", ClaudeCodeEffort.Arg(effort),
            "--tools", string.Empty,
            "--strict-mcp-config", "--mcp-config", configPath,
        ];

        if (server is not null)
        {
            // Pre-approved by name, and by name only: no other tool - built-in or from any other MCP
            // server - exists in this session for a broader rule to accidentally cover.
            arguments.Add("--allowedTools");
            arguments.Add($"mcp__{server.ServerName}__*");
        }

        arguments.AddRange([
            "--permission-prompts", "none",
            "--disable-slash-commands", "--no-session-persistence", "--setting-sources", string.Empty,
            "--settings", "{\"disableAllHooks\":true}",
        ]);

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            arguments.Add("--append-system-prompt");
            arguments.Add(systemPrompt);
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    sealed class TurnStream(ClaudeCodeMcpServer? server, ChatOptions? options)
    {
        bool _streamedAnyText;
        bool _initialized;
        int? _retriedStatus;

        internal string? ResponseId { get; private set; }

        internal ClaudeCodeStreamEvent? Result { get; private set; }

        internal ChatFinishReason? StopReason { get; private set; }

        internal ChatResponseUpdate? Read(ClaudeCodeStreamEvent parsed)
        {
            if (parsed.IsRetry)
            {
                // Keep the HTTP status of the CLI's retry so a later failure explains the request failure.
                _retriedStatus = parsed.HttpStatus ?? _retriedStatus;
                return null;
            }

            if (parsed.IsInit)
            {
                ValidateInitialization(parsed, server);
                _initialized = true;
                ResponseId = parsed.SessionId;
                return null;
            }

            RequireInitialization();
            ThrowIfFailure(parsed, _retriedStatus);
            if (parsed.HasStopReason) StopReason = parsed.FinishReason;
            return ReadAnswer(parsed);
        }

        internal ChatResponseUpdate? Fallback(ClaudeCodeStreamEvent result)
        {
            // Streamed deltas already compose this text; use the result only if none were forwarded.
            if (_streamedAnyText || string.IsNullOrEmpty(result.ResultText)) return null;
            return new ChatResponseUpdate(ChatRole.Assistant, result.ResultText) { ResponseId = ResponseId ?? result.SessionId };
        }

        void RequireInitialization()
        {
            if (server is not null && !_initialized)
            {
                throw new ClaudeCodeConversationFailed("Claude Code did not confirm the invocation's tool server connection.");
            }
        }

        ChatResponseUpdate? ReadAnswer(ClaudeCodeStreamEvent parsed)
        {
            if (parsed.IsPartialText && options?.ResponseFormat is not ChatResponseFormatJson)
            {
                _streamedAnyText = true;
                return new ChatResponseUpdate(ChatRole.Assistant, parsed.DeltaText) { ResponseId = ResponseId };
            }

            if (parsed.IsResult) Result = parsed;
            return null;
        }
    }

    sealed record TurnRequest(IReadOnlyList<ChatMessage> Messages, ChatOptions? Options, IReadOnlyList<string> OmittedControls, Action InvocationStarting);
}
