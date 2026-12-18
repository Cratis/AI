// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_WorkerRuntimeOptions.when_resolving_resources_for_a_size;

/// <summary>
/// Light uses its own requests as limits when it declares only requests, and inherits both standard values
/// for any resource it does not declare.
/// </summary>
public class and_only_the_light_size_is_declared_partly : Specification
{
    WorkerRuntimeOptions _options;
    WorkerResources _light;
    WorkerResources _standard;
    WorkerResources _heavy;

    void Establish() => _options = new()
    {
        CpuRequest = "500m",
        CpuLimit = "3",
        MemoryRequest = "2Gi",
        MemoryLimit = "4Gi",
        EphemeralStorageRequest = "3Gi",
        EphemeralStorageLimit = "20Gi",
        Light = new() { CpuRequest = "100m", MemoryRequest = "256Mi" }
    };

    void Because()
    {
        _light = _options.ResourcesFor(WorkerSize.Light);
        _standard = _options.ResourcesFor(WorkerSize.Standard);
        _heavy = _options.ResourcesFor(WorkerSize.Heavy);
    }

    [Fact] void should_use_the_declared_light_cpu_request() => _light.CpuRequest.ShouldEqual("100m");
    [Fact] void should_use_the_declared_light_memory_request() => _light.MemoryRequest.ShouldEqual("256Mi");
    [Fact] void should_limit_cpu_to_its_own_request() => _light.CpuLimit.ShouldEqual("100m");
    [Fact] void should_limit_memory_to_its_own_request() => _light.MemoryLimit.ShouldEqual("256Mi");
    [Fact] void should_inherit_the_storage_request() => _light.EphemeralStorageRequest.ShouldEqual("3Gi");
    [Fact] void should_inherit_the_storage_limit() => _light.EphemeralStorageLimit.ShouldEqual("20Gi");
    [Fact] void should_price_the_standard_size_by_the_options_own_values() => _standard.ShouldEqual(new WorkerResources("500m", "3", "2Gi", "4Gi", "3Gi", "20Gi"));
    [Fact] void should_price_an_undeclared_heavy_size_as_standard() => _heavy.ShouldEqual(_standard);
}
