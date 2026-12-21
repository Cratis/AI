// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.Listing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.AI.Providers.Refreshing;

/// <summary>
/// Keeps every Claude sign-in in the current tenant refreshed ahead of its expiry.
/// </summary>
/// <remarks>
/// Dispatch refreshes a sign-in before handing it to a worker, but completions, model discovery and
/// capacity readings use the recorded credential as it is. A Claude access token lasts eight hours,
/// so without a pass like this a provider that dispatched no work for a while would answer those with
/// an expired token. A host runs this on a schedule, once per tenant, more often than
/// <see cref="ClaudeSubscriptionCredential.MinimumRemainingLifetime"/>; ten minutes is plenty.
/// </remarks>
public interface IClaudeSubscriptionRefreshes
{
    /// <summary>
    /// Refreshes every Claude sign-in in the current tenant whose access token is close to running out.
    /// </summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>How many sign-ins were due.</returns>
    Task<int> RefreshDue(CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="IClaudeSubscriptionRefreshes"/>.
/// </summary>
/// <param name="providers">The provider list, to find the Anthropic providers.</param>
/// <param name="readModels">Reads each provider's credential.</param>
/// <param name="credentials">Refreshes and records a credential.</param>
/// <param name="options">Where the refresh margin is read from.</param>
/// <param name="timeProvider">The clock expiry is measured against.</param>
/// <param name="logger">The logger.</param>
public class ClaudeSubscriptionRefreshes(
    IMongoCollection<AIProvider> providers,
    IReadModels readModels,
    ISubscriptionCredentials credentials,
    IOptions<AIProviderOptions> options,
    TimeProvider timeProvider,
    ILogger<ClaudeSubscriptionRefreshes> logger) : IClaudeSubscriptionRefreshes
{
    /// <inheritdoc/>
    public async Task<int> RefreshDue(CancellationToken cancellationToken = default)
    {
        // Every Anthropic provider is read, not only those the list marks as signed in: a sign-in
        // record can also be pasted as a key, and the list cannot see inside a credential.
        var anthropic = await providers
            .Find(provider => provider.Type == AIProviderType.Anthropic)
            .ToListAsync(cancellationToken);

        var due = 0;
        foreach (var listed in anthropic)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var configured = await readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)listed.Id);
            if (configured is null || ClaudeSubscriptionCredential.TryParse(configured.ApiKey) is not { } credential ||
                !credential.NeedsRefresh(options.Value.SubscriptionRefreshMargin, timeProvider.GetUtcNow()))
            {
                continue;
            }

            due++;

            // A refusal has already alerted and logged inside EnsureCurrent; one provider failing must
            // not keep the others from being refreshed.
            if (await credentials.EnsureCurrent(listed.Id, configured.ApiKey, cancellationToken) is null)
            {
                logger.CouldNotRefresh(listed.Id);
            }
        }

        return due;
    }
}

/// <summary>
/// Log messages for <see cref="ClaudeSubscriptionRefreshes"/>.
/// </summary>
internal static partial class ClaudeSubscriptionRefreshesLog
{
    [LoggerMessage(LogLevel.Warning, "The Claude sign-in for provider {Provider} could not be refreshed ahead of its expiry")]
    internal static partial void CouldNotRefresh(this ILogger logger, AIProviderId provider);
}
