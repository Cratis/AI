// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_WorkerRuntimeOptions.when_resolving_resources_for_a_size;

public class and_a_size_limits_below_the_inherited_request : Specification
{
    WorkerRuntimeOptions _options;
    WorkerResources _light;

    void Establish() => _options = new()
    {
        CpuRequest = "500m",
        CpuLimit = "3",
        MemoryRequest = "2Gi",
        MemoryLimit = "4Gi",
        Light = new() { MemoryLimit = "1Gi" }
    };

    void Because() => _light = _options.ResourcesFor(WorkerSize.Light);

    [Fact] void should_lower_the_memory_request_to_the_limit() => _light.MemoryRequest.ShouldEqual("1Gi");
    [Fact] void should_use_the_declared_memory_limit() => _light.MemoryLimit.ShouldEqual("1Gi");
    [Fact] void should_inherit_the_cpu_request() => _light.CpuRequest.ShouldEqual("500m");
    [Fact] void should_inherit_the_cpu_limit() => _light.CpuLimit.ShouldEqual("3");
}
