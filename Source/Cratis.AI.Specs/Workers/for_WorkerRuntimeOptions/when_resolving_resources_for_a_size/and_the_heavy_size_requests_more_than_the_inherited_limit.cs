// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_WorkerRuntimeOptions.when_resolving_resources_for_a_size;

public class and_the_heavy_size_requests_more_than_the_inherited_limit : Specification
{
    WorkerRuntimeOptions _options;
    WorkerResources _heavy;

    void Establish() => _options = new()
    {
        CpuRequest = "500m",
        CpuLimit = "3",
        MemoryRequest = "2Gi",
        MemoryLimit = "4Gi",
        EphemeralStorageRequest = "3Gi",
        EphemeralStorageLimit = "20Gi",
        Heavy = new() { CpuRequest = "2", MemoryRequest = "8Gi" }
    };

    void Because() => _heavy = _options.ResourcesFor(WorkerSize.Heavy);

    [Fact] void should_use_the_declared_memory_request() => _heavy.MemoryRequest.ShouldEqual("8Gi");
    [Fact] void should_raise_the_memory_limit_to_the_request() => _heavy.MemoryLimit.ShouldEqual("8Gi");
    [Fact] void should_keep_the_cpu_limit_when_the_request_fits() => _heavy.CpuLimit.ShouldEqual("3");
    [Fact] void should_inherit_the_storage_request() => _heavy.EphemeralStorageRequest.ShouldEqual("3Gi");
    [Fact] void should_inherit_the_storage_limit() => _heavy.EphemeralStorageLimit.ShouldEqual("20Gi");
}
