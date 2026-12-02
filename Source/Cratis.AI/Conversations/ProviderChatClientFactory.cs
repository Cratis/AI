// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Providers;
using Cratis.AI.Providers.OpenAI;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Conversations;

/// <summary>
/// Represents an implementation of <see cref="IProviderChatClientFactory"/> on top of <see cref="AIChatClientFactory"/>.
/// </summary>
/// <param name="chatClients">The guarded SDK chat client factory.</param>
public class ProviderChatClientFactory(AIChatClientFactory chatClients) : IProviderChatClientFactory
{
    /// <inheritdoc/>
    public bool CanServe(ConfiguredAIProvider provider, ModelName model) =>
        provider.CanUseCredential &&
        (provider.Type != AIProviderType.OpenAI || !OpenAICredential.IsSubscriptionCredential(provider.ApiKey)) &&
        AIChatClientFactory.CanServe(provider.Type, provider.ApiKey, provider.Endpoint, model);

    /// <inheritdoc/>
    public Task<IChatClient?> Create(ConfiguredAIProvider provider, ModelName model) =>
        Task.FromResult(CanServe(provider, model) ? chatClients.Create(provider.Type, provider.ApiKey, provider.Endpoint, model.Value)?.Client : null);
}
