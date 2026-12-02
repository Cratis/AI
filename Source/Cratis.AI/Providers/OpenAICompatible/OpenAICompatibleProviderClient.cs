// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net.Http.Headers;
using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.OpenAICompatible;

/// <summary>
/// An <see cref="IAIProviderClient"/> for a self-hosted or third-party endpoint that speaks OpenAI's
/// chat-completions API shape (Ollama, LocalAI, and similar). Ported from Direct's
/// <c>AIProviders.OpenAICompatible.OpenAICompatibleProviderClient</c> (plan Section 5.2 step 3) - the
/// first concrete vendor client in the package, proving <see cref="IAIProviderClient"/> end to end.
/// </summary>
/// <param name="createOutboundClient">Creates the <see cref="HttpClient"/> requests are sent with.</param>
/// <param name="quotaTracker">Records what the response's rate-limit headers reported about the provider's remaining quota (Cratis/AI#337) - most gateways of this kind send none, so this is usually a no-op.</param>
/// <param name="logger">The logger.</param>
public class OpenAICompatibleProviderClient([FromKeyedServices(OutboundHttpRegistration.Name)] Func<HttpClient> createOutboundClient, IAIProviderQuotaTracker quotaTracker, ILogger<OpenAICompatibleProviderClient> logger) : IAIProviderImageClient
{
    /// <inheritdoc/>
    public AIProviderType Type => AIProviderType.OpenAICompatible;

    /// <inheritdoc/>
    public Task<LanguageModelResult> Complete(string prompt, ConfiguredAIProvider provider, ModelName model, Effort effort, CancellationToken cancellationToken = default) =>
        Complete(new(prompt, [], provider, model, effort), cancellationToken);

    /// <inheritdoc/>
    public async Task<LanguageModelResult> Complete(ImageCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var provider = request.Provider;
        if (provider.Type != Type || !provider.CanUseCredential)
        {
            return LanguageModelResult.Failure("Reconfigure the provider credential before using it");
        }

        var endpoint = provider.Endpoint?.Value.TrimEnd('/') ?? string.Empty;
        var requestUri = new Uri($"{endpoint}/v1/chat/completions");
        var apiKey = provider.ApiKey.ForUse();

        using var httpClient = createOutboundClient();
        return await OpenAIChatCompletionsProtocol.Complete(
            new(
                httpClient,
                requestUri,
                request.Model,
                headers =>
                {
                    // Many local gateways accept requests unauthenticated - only set the header when
                    // there is a key, rather than sending an empty Bearer token.
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    }
                },
                Type,
                provider.Id,
                provider.ApiKey,
                quotaTracker,
                logger),
            request,
            cancellationToken);
    }
}
