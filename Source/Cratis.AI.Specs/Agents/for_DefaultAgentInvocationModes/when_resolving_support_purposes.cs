// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.LanguageModels;

namespace Cratis.AI.Agents.for_DefaultAgentInvocationModes;

public class when_resolving_support_purposes : Specification
{
    readonly DefaultAgentInvocationModes _modes = new();
    readonly LanguageModelPurpose[] _chatPurposes =
    [
        AgentPurposes.SupportTriage,
        AgentPurposes.SupportReplyDrafting,
        AgentPurposes.SupportWorkItemAuthoring
    ];
    AgentInvocationMode _investigationResult;
    AgentInvocationMode[] _chatResults;

    void Because()
    {
        _investigationResult = _modes.For(AgentPurposes.SupportInvestigation);
        _chatResults = _chatPurposes.Select(_modes.For).ToArray();
    }

    [Fact] void should_run_support_investigation_as_a_job() => _investigationResult.ShouldEqual(AgentInvocationMode.Job);
    [Fact] void should_keep_the_other_support_purposes_as_chat() => _chatResults.ShouldEachConformTo(result => result == AgentInvocationMode.Chat);
}
