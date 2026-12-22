// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.AI.Providers.Anthropic;
using Cratis.Arc.Tenancy;
using Cratis.DependencyInjection;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// Runs the sign-in for a Claude subscription: offers the address to sign in at, then redeems the
/// code Anthropic shows the person once they have.
/// </summary>
[Obsolete("Held a sign-in in one process only. The sign-in commands now record the offer, so any replica can redeem it; use StartClaudeSubscriptionSignIn and CompleteClaudeSubscriptionSignIn.")]
public interface IClaudeSubscriptionSignIns
{
    /// <summary>
    /// Offers a new sign-in for a provider, replacing any earlier one that was not finished.
    /// </summary>
    /// <param name="provider">The provider being signed in.</param>
    /// <returns>Where to sign in, and until when the offer holds.</returns>
    ClaudeSubscriptionSignInOffer Begin(AIProviderId provider);

    /// <summary>
    /// Redeems what the person pasted after signing in.
    /// </summary>
    /// <param name="provider">The provider being signed in.</param>
    /// <param name="pasted">The code Anthropic showed - <c>code#state</c>, or the whole callback address.</param>
    /// <returns>The credential, or why there is none in words the person can act on.</returns>
    Task<Result<ClaudeSubscriptionCredential, string>> Complete(AIProviderId provider, string pasted);
}

/// <summary>
/// The default <see cref="IClaudeSubscriptionSignIns"/>.
/// <para>
/// The verifier that redeems a code is held in this process only, never recorded: it is a secret
/// for the few minutes it takes somebody to sign in. A restart or another replica answering the
/// paste loses it, and the person starts another sign-in - the same trade the ChatGPT device sign-in
/// makes rather than introducing durable state to hold a value that is about to be thrown away.
/// </para>
/// </summary>
/// <param name="tokens">Talks to Anthropic's OAuth endpoints.</param>
/// <param name="tenants">Keeps one tenant's sign-ins apart from another's.</param>
/// <param name="timeProvider">The clock offers expire by.</param>
/// <param name="logger">The logger.</param>
[Obsolete("Held a sign-in in one process only. The sign-in commands now record the offer, so any replica can redeem it; use StartClaudeSubscriptionSignIn and CompleteClaudeSubscriptionSignIn.")]
[Singleton]
public class ClaudeSubscriptionSignIns(
    IClaudeSubscriptionTokens tokens,
    ITenantIdAccessor tenants,
    TimeProvider timeProvider,
    ILogger<ClaudeSubscriptionSignIns> logger) : IClaudeSubscriptionSignIns
{
    /// <summary>
    /// How long an offer can be redeemed - long enough to find a browser and sign in, short enough
    /// that a verifier does not outlive its purpose.
    /// </summary>
    public static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(15);

    readonly ConcurrentDictionary<(TenantId Tenant, AIProviderId Provider), (ClaudeAuthorization Authorization, DateTimeOffset ExpiresAt)> _pending = new();

    /// <inheritdoc/>
    public ClaudeSubscriptionSignInOffer Begin(AIProviderId provider)
    {
        ForgetExpired();
        var authorization = tokens.BeginSignIn();
        var expiresAt = timeProvider.GetUtcNow().Add(OfferLifetime);
        _pending[(tenants.Current, provider)] = (authorization, expiresAt);
        logger.ClaudeSignInOffered(provider);
        return new(authorization.AuthorizationUrl, expiresAt);
    }

    /// <inheritdoc/>
    public async Task<Result<ClaudeSubscriptionCredential, string>> Complete(AIProviderId provider, string pasted)
    {
        ForgetExpired();
        var key = (tenants.Current, provider);
        if (!_pending.TryGetValue(key, out var pending))
        {
            return "There is no sign-in waiting for this provider any more - it expired, or the service restarted. Start another one.";
        }

        var (code, state) = ClaudeSignInCode.Parse(pasted);
        if (string.IsNullOrWhiteSpace(code))
        {
            return "Paste the code Anthropic shows after you sign in.";
        }

        if (state is not null && state != pending.Authorization.State)
        {
            return "That code belongs to a different sign-in. Paste the code from the page the latest Sign in with Claude link opened.";
        }

        var credential = await tokens.CompleteSignIn(pending.Authorization, code);
        if (credential is null)
        {
            logger.ClaudeSignInRefused(provider);
            return "Anthropic did not accept the code. Codes can be used once and only for a short while - start another sign-in.";
        }

        _pending.TryRemove(key, out _);
        logger.ClaudeSignInCompleted(provider);
        return credential;
    }

    void ForgetExpired()
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (key, pending) in _pending)
        {
            if (pending.ExpiresAt <= now)
            {
                _pending.TryRemove(key, out _);
            }
        }
    }
}

/// <summary>
/// Log messages for a Claude subscription sign-in. Nothing secret is logged.
/// </summary>
internal static partial class ClaudeSubscriptionSignInsLog
{
    [LoggerMessage(LogLevel.Information, "Offered a Claude subscription sign-in for provider {Provider}")]
    internal static partial void ClaudeSignInOffered(this ILogger logger, AIProviderId provider);

    [LoggerMessage(LogLevel.Information, "A Claude subscription sign-in completed for provider {Provider}")]
    internal static partial void ClaudeSignInCompleted(this ILogger logger, AIProviderId provider);

    [LoggerMessage(LogLevel.Warning, "Anthropic refused the code pasted for a Claude subscription sign-in for provider {Provider}")]
    internal static partial void ClaudeSignInRefused(this ILogger logger, AIProviderId provider);
}
