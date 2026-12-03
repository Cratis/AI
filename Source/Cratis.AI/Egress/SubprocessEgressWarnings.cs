// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Egress;

/// <summary>Reports configured subprocess exemptions when the host starts.</summary>
/// <param name="providers">The provider types exempt from subprocess isolation.</param>
/// <param name="logger">The host logger.</param>
internal sealed partial class SubprocessEgressWarnings(IReadOnlySet<AIProviderType> providers, ILogger<SubprocessEgressWarnings> logger) : IHostedService
{
    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var type in providers)
        {
            ExemptionConfigured(logger, type);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Warns that a child is allowed to launch without network egress enforcement.</summary>
    /// <param name="logger">The host logger.</param>
    /// <param name="providerType">The exempt provider type.</param>
    [LoggerMessage(LogLevel.Warning, "Allowing a subprocess for {ProviderType} to launch without a network egress guard")]
    internal static partial void AllowUnguardedLaunch(ILogger logger, AIProviderType providerType);

    [LoggerMessage(LogLevel.Warning, "Subprocess egress exemption configured for {ProviderType}; independently isolate the child and remove this exemption")]
    static partial void ExemptionConfigured(ILogger logger, AIProviderType providerType);
}
