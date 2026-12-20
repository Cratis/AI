// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net.Http.Headers;
using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.OpenAI;

/// <summary>
/// An <see cref="IAIProviderClient"/> for OpenAI's public chat-completions API. Ported from
/// Direct's <c>AIProviders.OpenAI.OpenAIProviderClient</c> (plan Section 5.2 step 3).
/// </summary>
/// <param name="httpClientFactory">Creates the <see cref="HttpClient"/> requests are sent with.</param>
/// <param name="quotaTracker">Records what the response's rate-limit headers reported about the provider's remaining quota (Cratis/AI#337).</param>
/// <param name="logger">The logger.</param>
public class OpenAIProviderClient(IHttpClientFactory httpClientFactory, IAIProviderQuotaTracker quotaTracker, ILogger<OpenAIProviderClient> logger) : IAIProviderImageClient, IAIProviderImageGenerationClient
{
    const string ChatCompletionsUrl = "https://api.openai.com/v1/chat/completions";

    /// <inheritdoc/>
    public AIProviderType Type => AIProviderType.OpenAI;

    /// <summary>Gets the checked egress authority for package-managed requests, if opted in.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public Task<LanguageModelResult> Complete(string prompt, ConfiguredAIProvider provider, ModelName model, Effort effort, CancellationToken cancellationToken = default) =>
        Complete(new(prompt, [], provider, model, effort), cancellationToken);

    /// <inheritdoc/>
    public async Task<LanguageModelResult> Complete(ImageCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var provider = request.Provider;

        // A ChatGPT subscription authenticates against the ChatGPT backend a Codex-style harness
        // provider talks to, not against api.openai.com - which answers 401 to it. That is the same
        // shape of failure a `claude setup-token` token pasted into an Anthropic API key field
        // produces, and the same lesson: name the configuration that is wrong rather than letting
        // the vendor's unexplained 401 be the only trace. The credential is perfectly good; it just
        // cannot be spent here, so this says where it can be.
        if (OpenAICredential.IsSubscriptionCredential(provider.ApiKey))
        {
            logger.SubscriptionCredentialCannotServeChat(Type);
            return LanguageModelResult.Failure(
                "This OpenAI provider is configured with a ChatGPT subscription, which only a worker session's harness can use. Chat completions need an OpenAI API key - configure one, or point this agent at a provider that has one.");
        }

        try
        {
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(new Uri(ChatCompletionsUrl), Egress.SlotFor(provider, CredentialPurpose.Completion), hasCredential: true);
            return await OpenAIChatCompletionsProtocol.Complete(
                new(
                    httpClient,
                    new Uri(ChatCompletionsUrl),
                    request.Model,
                    headers => headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey.ForUse()),
                    Type,
                    provider.Id,
                    provider.ApiKey,
                    quotaTracker,
                    logger),
                request,
                cancellationToken);
        }
        catch (HttpRequestException exception) when (Egress is not null)
        {
            return LanguageModelResult.Failure(exception.Message);
        }
    }

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Generate(ImageGenerationRequest request, CancellationToken cancellationToken = default) =>
        SendImageRequest(request.Provider, request.Model, "generations", call => OpenAIImagesProtocol.Generate(call, request, cancellationToken));

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Edit(ImageEditRequest request, CancellationToken cancellationToken = default) =>
        SendImageRequest(request.Provider, request.Model, "edits", call => OpenAIImagesProtocol.Edit(call, request, cancellationToken));

    async Task<Result<GeneratedImages, ImageModelFailure>> SendImageRequest(
        ConfiguredAIProvider provider,
        ModelName model,
        string operation,
        Func<ChatCompletionsCall, Task<Result<GeneratedImages, ImageModelFailure>>> send)
    {
        if (OpenAICredential.IsSubscriptionCredential(provider.ApiKey))
        {
            return ImageModelFailure.Failed(
                "This OpenAI provider is configured with a ChatGPT subscription, which only a worker session's harness can use. Image requests need an OpenAI API key - configure one, or point this agent at a provider that has one.");
        }

        var requestUri = new Uri($"https://api.openai.com/v1/images/{operation}");

        try
        {
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(requestUri, Egress.SlotFor(provider, CredentialPurpose.Completion), hasCredential: true);
            return await send(new(httpClient, requestUri, model, headers => headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey.ForUse()), Type, provider.Id, provider.ApiKey, quotaTracker, logger));
        }
        catch (HttpRequestException exception) when (Egress is not null)
        {
            return ImageModelFailure.Failed(exception.Message);
        }
    }
}
