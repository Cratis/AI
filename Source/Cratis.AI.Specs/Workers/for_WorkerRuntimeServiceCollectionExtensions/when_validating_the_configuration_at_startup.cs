// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_WorkerRuntimeServiceCollectionExtensions;

public class when_validating_the_configuration_at_startup : Specification
{
    const string Section = WorkerRuntimeOptions.SectionName;

    [Theory]
    [InlineData("CpuRequest", "4", "CpuLimit", "3")]
    [InlineData("Light:MemoryRequest", "1Gi", "Light:MemoryLimit", "512Mi")]
    [InlineData("Heavy:EphemeralStorageRequest", "30Gi", "Heavy:EphemeralStorageLimit", "20Gi")]
    [InlineData("Heavy:CpuRequest", "lots", null, null)]
    [InlineData("MaximumHeavyWorkers", "0", null, null)]
    public void should_reject_invalid_configuration_and_name_the_key(string key, string value, string? otherKey, string? otherValue)
    {
        var exception = Validate(key, value, otherKey, otherValue);

        exception.ShouldBeOfExactType<OptionsValidationException>();
        exception!.Message.ShouldContain($"{Section}:{key}");
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("MemoryLimit", "4Gi", "Heavy:MemoryRequest", "8Gi")]
    [InlineData("MemoryRequest", "2Gi", "Light:MemoryLimit", "1Gi")]
    public void should_accept_empty_or_resolvable_configuration(string? key, string? value, string? otherKey, string? otherValue) =>
        Validate(key, value, otherKey, otherValue).ShouldBeNull();

    static Exception? Validate(string? key, string? value, string? otherKey, string? otherValue)
    {
        var entries = new Dictionary<string, string?>();
        if (key is not null)
        {
            entries[$"{Section}:{key}"] = value;
        }
        if (otherKey is not null)
        {
            entries[$"{Section}:{otherKey}"] = otherValue;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(entries).Build();
        using var services = new ServiceCollection().AddWorkerRuntime(configuration).BuildServiceProvider();
        return Catch.Exception(() => _ = services.GetRequiredService<IOptions<WorkerRuntimeOptions>>().Value);
    }
}
