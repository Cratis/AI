// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Harnesses;

/// <summary>
/// The CLI harness an agent session runs under when it is a job invocation, driving a coding agent
/// inside a worker container - as opposed to a chat/conversation invocation, which talks to its AI
/// provider directly and touches no harness. Ported from Direct's <c>Agents.Harness</c> (plan Section 5.6).
/// </summary>
public enum Harness
{
    /// <summary>
    /// The Claude Code CLI (<c>@anthropic-ai/claude-code</c>). Requires the session's resolved AI
    /// provider to be an Anthropic one, whose key travels as <c>ANTHROPIC_API_KEY</c>.
    /// </summary>
    Claude = 0,

    /// <summary>
    /// The Pi coding agent CLI (<c>@earendil-works/pi-coding-agent</c>), driven over its
    /// <c>--mode rpc</c> newline-delimited JSON protocol - see <c>Source/AgentHarnesses/entrypoint.sh</c>.
    /// Its vendor reach (Anthropic, OpenAI, Azure OpenAI, an OpenAI-compatible gateway) is broader
    /// than Claude Code's Anthropic-only support.
    /// </summary>
    Pi = 1,

    /// <summary>
    /// GitHub's Copilot CLI (<c>@github/copilot</c>), driven in its programmatic mode
    /// (<c>copilot -p</c>, JSONL output) - see <c>Source/AgentHarnesses/entrypoint.sh</c>'s
    /// <c>run_copilot()</c>. It authenticates against a GitHub account's Copilot entitlement only -
    /// the credential travels as <c>COPILOT_GITHUB_TOKEN</c>, the highest-precedence variable the
    /// CLI reads - so it runs against a Copilot provider and no other vendor.
    /// </summary>
    Copilot = 2,

    /// <summary>
    /// OpenAI's Codex CLI (<c>@openai/codex</c>), driven with <c>codex exec</c>. It runs against
    /// an OpenAI provider with an API key delivered as <c>CODEX_API_KEY</c>. This repository's
    /// worker images do not run this CLI; use a runner that advertises <c>codex</c>.
    /// </summary>
    Codex = 3,

    /// <summary>
    /// The OpenCode CLI, driven with <c>opencode run</c>. It runs against an Anthropic or OpenAI
    /// provider with an API key delivered as <c>ANTHROPIC_API_KEY</c> or <c>OPENAI_API_KEY</c>.
    /// This repository's worker images do not run this CLI; use a runner that advertises <c>opencode</c>.
    /// </summary>
    OpenCode = 4,
}
