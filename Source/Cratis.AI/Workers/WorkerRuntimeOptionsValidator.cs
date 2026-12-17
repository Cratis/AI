// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers;

/// <summary>Validates the configured worker quantities and heavy worker cap.</summary>
internal sealed class WorkerRuntimeOptionsValidator : IValidateOptions<WorkerRuntimeOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, WorkerRuntimeOptions options)
    {
        const string section = WorkerRuntimeOptions.SectionName;
        var failures = new List<string>();
        var defaultSize = new WorkerSizeResources
        {
            CpuRequest = options.CpuRequest,
            CpuLimit = options.CpuLimit,
            MemoryRequest = options.MemoryRequest,
            MemoryLimit = options.MemoryLimit,
            EphemeralStorageRequest = options.EphemeralStorageRequest,
            EphemeralStorageLimit = options.EphemeralStorageLimit
        };
        ValidateSize(section, defaultSize, failures);
        if (options.Light is { } light)
        {
            ValidateSize($"{section}:{nameof(options.Light)}", light, failures);
        }
        if (options.Heavy is { } heavy)
        {
            ValidateSize($"{section}:{nameof(options.Heavy)}", heavy, failures);
        }
        if (options.MaximumHeavyWorkers is < 1)
        {
            failures.Add($"{section}:{nameof(options.MaximumHeavyWorkers)} must be at least 1 when set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    static void ValidateSize(string prefix, WorkerSizeResources resources, List<string> failures)
    {
        ValidatePair($"{prefix}:Cpu", resources.CpuRequest, resources.CpuLimit, failures);
        ValidatePair($"{prefix}:Memory", resources.MemoryRequest, resources.MemoryLimit, failures);
        ValidatePair($"{prefix}:EphemeralStorage", resources.EphemeralStorageRequest, resources.EphemeralStorageLimit, failures);
    }

    static void ValidatePair(string resourcePrefix, string? request, string? limit, List<string> failures)
    {
        var requestKey = $"{resourcePrefix}Request";
        var limitKey = $"{resourcePrefix}Limit";
        var requested = ValidateQuantity(requestKey, request, failures);
        var allowed = ValidateQuantity(limitKey, limit, failures);
        if (requested > allowed)
        {
            failures.Add($"{requestKey} '{request}' is greater than {limitKey} '{limit}'; Kubernetes rejects a container whose request exceeds its limit.");
        }
    }

    static decimal? ValidateQuantity(string key, string? value, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (WorkerResourceQuantity.TryParse(value, out var amount))
        {
            return amount;
        }

        failures.Add($"{key} '{value}' is not a Kubernetes quantity.");
        return null;
    }
}
