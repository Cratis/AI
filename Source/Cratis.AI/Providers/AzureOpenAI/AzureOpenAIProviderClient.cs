// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.AzureOpenAI;

/// <summary>
/// An <see cref="IAIProviderClient"/> for an Azure OpenAI deployment - the <c>model</c> parameter on
/// <see cref="Complete(string, ConfiguredAIProvider, ModelName, Effort, CancellationToken)"/> is the Azure deployment name, since Azure OpenAI addresses a model by the
/// name it was deployed under rather than a shared model identifier. Ported from Direct's
/// <c>AIProviders.AzureOpenAI.AzureOpenAIProviderClient</c> (plan Section 5.2 step 3).
/// </summary>
/// <param name="httpClientFactory">Creates the <see cref="HttpClient"/> requests are sent with.</param>
/// <param name="quotaTracker">Records what the response's rate-limit headers reported about the provider's remaining quota (Cratis/AI#337).</param>
/// <param name="logger">The logger.</param>
public class AzureOpenAIProviderClient(IHttpClientFactory httpClientFactory, IAIProviderQuotaTracker quotaTracker, ILogger<AzureOpenAIProviderClient> logger) : IAIProviderImageClient, IAIProviderImageGenerationClient
{
    const string ApiVersion = "2024-06-01";
    const string ImagesApiVersion = "2025-04-01-preview";

    /// <inheritdoc/>
    public AIProviderType Type => AIProviderType.AzureOpenAI;

    /// <summary>Gets the checked egress authority for package-managed requests, if opted in.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public Task<LanguageModelResult> Complete(string prompt, ConfiguredAIProvider provider, ModelName model, Effort effort, CancellationToken cancellationToken = default) =>
        Complete(new(prompt, [], provider, model, effort), cancellationToken);

    /// <inheritdoc/>
    public async Task<LanguageModelResult> Complete(ImageCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var provider = request.Provider;
        var endpoint = provider.Endpoint?.Value.TrimEnd('/') ?? string.Empty;
        var requestUri = new Uri($"{endpoint}/openai/deployments/{Uri.EscapeDataString(request.Model.Value)}/chat/completions?api-version={ApiVersion}");

        try
        {
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(provider, requestUri, Egress.SlotFor(provider, CredentialPurpose.Completion), hasCredential: true);
            return await OpenAIChatCompletionsProtocol.Complete(
                new(
                    httpClient,
                    requestUri,
                    request.Model,
                    headers => headers.Add("api-key", provider.ApiKey.ForUse()),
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
        var endpoint = provider.Endpoint?.Value.TrimEnd('/') ?? string.Empty;
        var requestUri = new Uri($"{endpoint}/openai/deployments/{Uri.EscapeDataString(model.Value)}/images/{operation}?api-version={ImagesApiVersion}");

        try
        {
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(provider, requestUri, Egress.SlotFor(provider, CredentialPurpose.Completion), hasCredential: true);
            return await send(new(httpClient, requestUri, model, headers => headers.Add("api-key", provider.ApiKey.ForUse()), Type, provider.Id, provider.ApiKey, quotaTracker, logger));
        }
        catch (HttpRequestException exception) when (Egress is not null)
        {
            return ImageModelFailure.Failed(exception.Message);
        }
    }
}
