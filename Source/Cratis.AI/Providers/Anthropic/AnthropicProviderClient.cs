// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json.Nodes;
using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.Anthropic;

/// <summary>
/// An <see cref="IAIProviderClient"/> for Anthropic, over the Messages API or a Claude subscription.
/// </summary>
/// <param name="httpClientFactory">Creates the <see cref="HttpClient"/> requests are sent with.</param>
/// <param name="quotaTracker">Records what the response's rate-limit headers reported about the provider's remaining quota (Cratis/AI#337).</param>
/// <param name="claudeCode">Completes against a Claude subscription, which the messages API will not serve.</param>
/// <param name="logger">The logger.</param>
public class AnthropicProviderClient(
    IHttpClientFactory httpClientFactory,
    IAIProviderQuotaTracker quotaTracker,
    IClaudeCodeCompletion claudeCode,
    ILogger<AnthropicProviderClient> logger) : IAIProviderImageClient
{
    const string BaseUrl = "https://api.anthropic.com";

    /// <inheritdoc/>
    public AIProviderType Type => AIProviderType.Anthropic;

    /// <summary>Gets the checked egress authority for package-managed requests, if opted in.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public Task<LanguageModelResult> Complete(string prompt, ConfiguredAIProvider provider, ModelName model, Effort effort, CancellationToken cancellationToken = default) =>
        Complete(new(prompt, [], provider, model, effort), cancellationToken);

    /// <inheritdoc/>
    public async Task<LanguageModelResult> Complete(ImageCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var (prompt, images, provider, model, effort) = request;

        // A Claude subscription authenticates with an OAuth token that the messages API rejects
        // outright - it is only accepted by the Claude Code transport, so the credential decides
        // which way the completion goes rather than any configuration.
        if (AnthropicCredential.IsOAuthToken(provider.ApiKey))
        {
            if (images.Count > 0)
            {
                return LanguageModelResult.Failure("Image completions need an Anthropic API key - a Claude subscription cannot take images");
            }

            return Egress is null
                ? await claudeCode.Complete(prompt, provider.ApiKey, model, effort, cancellationToken)
                : await ((ClaudeCodeCompletion)claudeCode).CompleteFor(
                    provider.Type, prompt, provider.ApiKey, model, effort, Egress.SlotFor(provider, CredentialPurpose.Completion), cancellationToken);
        }

        try
        {
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(new Uri($"{BaseUrl}/v1/messages"), Egress.SlotFor(provider, CredentialPurpose.Completion), hasCredential: true);
            var payload = BuildPayload(model, prompt, images, effort).ToJsonString();

            using var message = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/v1/messages")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            AddCredential(message, provider.ApiKey);
            message.Headers.Add("anthropic-version", "2023-06-01");

            HttpResponseMessage response;
            try
            {
                response = await VendorResponses.Send(httpClient, message, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                logger.NetworkFailure(exception, Type);
                return LanguageModelResult.TransientFailure($"The language model API could not be reached: {exception.Message}");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The HttpClient's own request timeout, not the caller's cancellation - a slow vendor is
                // exactly the kind of thing worth another attempt at, possibly against a less-loaded one.
                logger.RequestTimedOut(Type);
                return LanguageModelResult.TransientFailure("The language model API did not respond in time");
            }

            using (response)
            {
                quotaTracker.Report(provider.Id, Type, response);

                if (!response.IsSuccessStatusCode)
                {
                    var failure = await TransientProviderFailures.FromResponse(response, Type, model.Value, provider.Id, provider.ApiKey, cancellationToken);
                    logger.UnexpectedStatusCode(provider.Id, Type, failure.Model, (int)response.StatusCode, failure.ErrorType, failure.ErrorCode, failure.RetryAfter, failure.Result.RetryAfter, failure.Body);
                    return failure.Result;
                }

                return await ReadCompletion(response, model, cancellationToken);
            }
        }
        catch (HttpRequestException exception) when (Egress is not null)
        {
            return LanguageModelResult.Failure(exception.Message);
        }
    }

    /// <summary>
    /// Builds the Messages API request body, translating <paramref name="effort"/> into Anthropic's
    /// extended-thinking shape: <see cref="Effort.Low"/> sends no <c>thinking</c> block at all
    /// (thinking disabled is the API default); every other tier enables it with an increasing
    /// <c>budget_tokens</c>, and <c>max_tokens</c> is raised alongside it since the API requires
    /// <c>max_tokens</c> to exceed the thinking budget.
    /// </summary>
    /// <param name="model">The model to run the completion on.</param>
    /// <param name="prompt">The prompt.</param>
    /// <param name="effort">The reasoning effort to translate.</param>
    /// <returns>The request body.</returns>
    internal static JsonObject BuildPayload(ModelName model, string prompt, Effort effort) => BuildPayload(model, prompt, [], effort);

    /// <summary>
    /// Builds the Messages API request body for a prompt with images: <c>content</c> becomes an array
    /// of base64 <c>image</c> blocks followed by the prompt's <c>text</c> block. With no images the
    /// body is exactly the text-only one.
    /// </summary>
    /// <param name="model">The model to run the completion on.</param>
    /// <param name="prompt">The prompt.</param>
    /// <param name="images">The images the prompt is about.</param>
    /// <param name="effort">The reasoning effort to translate.</param>
    /// <returns>The request body.</returns>
    internal static JsonObject BuildPayload(ModelName model, string prompt, IReadOnlyList<LanguageModelImage> images, Effort effort)
    {
        var (budgetTokens, maxTokens) = ThinkingBudgetFor(effort);
        var payload = new JsonObject
        {
            ["model"] = model.Value,
            ["max_tokens"] = maxTokens,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = ContentFor(prompt, images) }),
        };

        if (budgetTokens is { } budget)
        {
            if (UsesAdaptiveThinking(model))
            {
                // Models from generation 5 refuse a thinking budget outright ("thinking.type.enabled is not
                // supported for this model") - they decide how much to think, steered by an effort level.
                payload["thinking"] = new JsonObject { ["type"] = "adaptive" };
                payload["output_config"] = new JsonObject { ["effort"] = effort == Effort.Medium ? "medium" : "high" };
            }
            else
            {
                payload["thinking"] = new JsonObject { ["type"] = "enabled", ["budget_tokens"] = budget };
            }
        }

        return payload;
    }

    static JsonNode ContentFor(string prompt, IReadOnlyList<LanguageModelImage> images)
    {
        if (images.Count == 0)
        {
            return JsonValue.Create(prompt);
        }

        var blocks = new JsonArray();
        foreach (var image in images)
        {
            blocks.Add(new JsonObject
            {
                ["type"] = "image",
                ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = image.MediaType, ["data"] = Convert.ToBase64String(image.Data.Span) },
            });
        }

        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = prompt });
        return blocks;
    }

    /// <summary>
    /// Whether the model only accepts adaptive thinking - every Claude model of generation 5 and later.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <returns><see langword="true"/> when a thinking budget would be rejected.</returns>
    internal static bool UsesAdaptiveThinking(ModelName model)
    {
        var parts = model.Value.Split('-');
        return parts.Length > 2 &&
            parts[0].Equals("claude", StringComparison.OrdinalIgnoreCase) &&
            parts[1].Length > 0 && !char.IsDigit(parts[1][0]) &&
            int.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var generation) &&
            generation >= 5;
    }

    /// <summary>
    /// Maps an <see cref="Effort"/> tier to an extended-thinking token budget and the accompanying
    /// <c>max_tokens</c> - <see langword="null"/> for <see cref="Effort.Low"/> means thinking stays
    /// disabled; the API requires <c>budget_tokens</c> to be at least 1024 and strictly less than
    /// <c>max_tokens</c>, hence <c>max_tokens</c> growing with the budget.
    /// </summary>
    /// <param name="effort">The reasoning effort tier.</param>
    /// <returns>The thinking token budget (or <see langword="null"/> to disable it) and the <c>max_tokens</c> to send alongside it.</returns>
    internal static (int? BudgetTokens, int MaxTokens) ThinkingBudgetFor(Effort effort) => effort switch
    {
        Effort.Low => (null, 4096),
        Effort.Medium => (4096, 8192),
        Effort.High => (8192, 16384),
        Effort.ExtraHigh => (16384, 24576),
        _ => (null, 4096),
    };

    /// <summary>
    /// Authenticates the request the way the configured credential's own kind requires - see
    /// <see cref="AnthropicCredential"/>.
    /// </summary>
    /// <param name="request">The request being built.</param>
    /// <param name="apiKey">The provider's configured credential.</param>
    static void AddCredential(HttpRequestMessage request, AIProviderApiKey apiKey)
    {
        foreach (var (name, value) in AnthropicCredential.HeadersFor(apiKey))
        {
            request.Headers.Add(name, value);
        }
    }

    static LanguageModelUsage? UsageFrom(JsonObject? body)
    {
        if (body?["usage"] is not JsonObject usage)
        {
            return null;
        }

        var input = usage["input_tokens"]?.GetValue<long>() ?? 0L;
        var output = usage["output_tokens"]?.GetValue<long>() ?? 0L;
        return new(new Usage.InputTokens(input), new Usage.OutputTokens(output));
    }

    /// <summary>
    /// Parses a successful Messages API response into a <see cref="LanguageModelResult"/>.
    /// </summary>
    /// <param name="response">The successful response.</param>
    /// <param name="model">The model the completion ran on.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>The <see cref="LanguageModelResult"/>.</returns>
    async Task<LanguageModelResult> ReadCompletion(HttpResponseMessage response, ModelName model, CancellationToken cancellationToken)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;
        var text = (body?["content"] as JsonArray)?
            .OfType<JsonObject>()
            .Where(block => block["type"]?.GetValue<string>() == "text")
            .Select(block => block["text"]?.GetValue<string>() ?? string.Empty)
            .FirstOrDefault();

        if (string.IsNullOrEmpty(text))
        {
            logger.NoTextReturned(Type);
            return LanguageModelResult.Failure("The language model returned no text");
        }

        return LanguageModelResult.Success(text, UsageFrom(body), model);
    }
}
