// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Harnesses.for_Harness;

public class when_naming_harnesses : Specification
{
    [Fact] void should_name_claude() => ContractFor(Harness.Claude).ShouldEqual((0, "claude"));
    [Fact] void should_name_pi() => ContractFor(Harness.Pi).ShouldEqual((1, "pi"));
    [Fact] void should_name_copilot() => ContractFor(Harness.Copilot).ShouldEqual((2, "copilot"));
    [Fact] void should_name_codex() => ContractFor(Harness.Codex).ShouldEqual((3, "codex"));
    [Fact] void should_name_open_code() => ContractFor(Harness.OpenCode).ShouldEqual((4, "opencode"));

    static (int Value, string Name) ContractFor(Harness harness) => ((int)harness, harness.ToString().ToLowerInvariant());
}
