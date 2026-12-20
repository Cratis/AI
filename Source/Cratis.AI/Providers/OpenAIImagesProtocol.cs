// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.RateLimiting;
using Cratis.Monads;

namespace Cratis.AI.Providers;

/// <summary>Sends OpenAI-shaped image requests and accepts only embedded image bytes in the response.</summary>
public static class OpenAIImagesProtocol
{
    /// <summary>The maximum byte length of an edit input.</summary>
    internal const int MaxEditImageBytes = 50_000_000;

    /// <summary>The maximum buffered image response length in bytes.</summary>
    internal const int MaxResponseBytes = 64 * 1024 * 1024;

    /// <summary>The maximum decoded length of one returned image in bytes.</summary>
    internal const int MaxDecodedImageBytes = 16 * 1024 * 1024;
    const int MaxEncodedImageLength = (MaxDecodedImageBytes + 2) / 3 * 4;

    static readonly string[] _refusalCodes = ["content_policy_violation", "moderation_blocked", "content_filter"];

    /// <summary>Generates images from a prompt.</summary>
    /// <param name="call">Where and how to send the request.</param>
    /// <param name="request">The generation parameters.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The generated images or the classified failure.</returns>
    public static async Task<Result<GeneratedImages, ImageModelFailure>> Generate(ChatCompletionsCall call, ImageGenerationRequest request, CancellationToken cancellationToken = default)
    {
        using var content = new StringContent(BuildGenerationPayload(request).ToJsonString(), Encoding.UTF8, "application/json");
        return await Send(call, content, request.Count, cancellationToken);
    }

    /// <summary>Edits one input image using a prompt.</summary>
    /// <param name="call">Where and how to send the request.</param>
    /// <param name="request">The edit parameters.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The edited images or the classified failure.</returns>
    public static async Task<Result<GeneratedImages, ImageModelFailure>> Edit(ChatCompletionsCall call, ImageEditRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Image.Data.Length > MaxEditImageBytes)
        {
            return ImageModelFailure.InvalidRequest($"The edit image exceeds the {MaxEditImageBytes}-byte limit");
        }

        var mediaType = request.Image.MediaType.ToLowerInvariant();
        var extension = mediaType == "image/jpeg" ? "jpg" : mediaType["image/".Length..];
        using var imagePart = new ReadOnlyMemoryContent(request.Image.Data);
        imagePart.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        using var prompt = new StringContent(request.Prompt);
        using var model = new StringContent(request.Model.Value);
        using var size = new StringContent(request.Size.ToString());
        using var count = new StringContent("1");
        using var responseFormat = RequestsBase64(request.Model) ? new StringContent("b64_json") : null;
        using var payload = new MultipartFormDataContent();

        // Azure documents the array form even when the request contains a single image.
        payload.Add(imagePart, call.Vendor == AIProviderType.AzureOpenAI ? "image[]" : "image", $"image.{extension}");
        payload.Add(prompt, "prompt");
        payload.Add(model, "model");
        payload.Add(size, "size");
        payload.Add(count, "n");
        if (responseFormat is not null) payload.Add(responseFormat, "response_format");
        return await Send(call, payload, 1, cancellationToken);
    }

    /// <summary>Creates the JSON body for an image generation request.</summary>
    /// <param name="request">The generation parameters.</param>
    /// <returns>The request body.</returns>
    internal static JsonObject BuildGenerationPayload(ImageGenerationRequest request)
    {
        var payload = new JsonObject
        {
            ["model"] = request.Model.Value,
            ["prompt"] = request.Prompt,
            ["n"] = request.Count,
            ["size"] = request.Size.ToString(),
        };
        if (RequestsBase64(request.Model)) payload["response_format"] = "b64_json";
        return payload;
    }

    /// <summary>Identifies an image type from its signature.</summary>
    /// <param name="bytes">The returned image bytes.</param>
    /// <returns>The media type, or the generic binary type when not recognized.</returns>
    internal static string MediaTypeOf(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, ..] => "image/png",
        [0xff, 0xd8, 0xff, ..] => "image/jpeg",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => "image/webp",
        _ => "application/octet-stream",
    };

    static bool RequestsBase64(string model) => !model.Contains("gpt-image", StringComparison.OrdinalIgnoreCase);

    static async Task<Result<GeneratedImages, ImageModelFailure>> Send(ChatCompletionsCall call, HttpContent content, int requestedCount, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, call.RequestUri) { Content = content };
        call.ConfigureHeaders(request.Headers);
        try
        {
            using var response = await VendorResponses.Send(call.HttpClient, request, cancellationToken, MaxResponseBytes);
            call.QuotaTracker.Report(call.ProviderId, call.Vendor, response);
            if (!response.IsSuccessStatusCode) return await Classify(call, response, cancellationToken);

            return await ReadImages(response.Content, call, requestedCount, cancellationToken);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded && !cancellationToken.IsCancellationRequested)
        {
            return ImageModelFailure.Failed("The image API response exceeded the byte limit");
        }
        catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested)
        {
            return ImageModelFailure.Unavailable("The image API could not be reached");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ImageModelFailure.TimedOut("The image API did not respond in time");
        }
        catch (JsonException)
        {
            return ImageModelFailure.Failed("The image API returned malformed JSON");
        }
    }

    static async Task<ImageModelFailure> Classify(ChatCompletionsCall call, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var failure = await TransientProviderFailures.FromResponse(response, call.Vendor, call.Model, call.ProviderId, call.ApiKey, cancellationToken);
        var result = failure.Result;
        var reason = result.FailureReason;
        if (failure.ErrorCode is { } code && _refusalCodes.Contains(code, StringComparer.OrdinalIgnoreCase))
        {
            return ImageModelFailure.Refused(reason);
        }

        if (result.IsQuotaExhausted) return ImageModelFailure.QuotaExhausted(reason);
        if (!result.IsTransient) return ImageModelFailure.Failed(reason);
        return response.StatusCode == HttpStatusCode.TooManyRequests || ProviderRateLimit.IsIndicatedBy(reason)
            ? ImageModelFailure.RateLimited(reason, result.RetryAfter)
            : ImageModelFailure.Unavailable(reason, result.RetryAfter);
    }

    static async Task<Result<GeneratedImages, ImageModelFailure>> ReadImages(HttpContent content, ChatCompletionsCall call, int requestedCount, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return ReadImages(document.RootElement, call, requestedCount);
    }

    static Result<GeneratedImages, ImageModelFailure> ReadImages(JsonElement body, ChatCompletionsCall call, int requestedCount)
    {
        if (!TryGetProperty(body, "data", JsonValueKind.Array, out var data) || data.GetArrayLength() == 0)
        {
            return ImageModelFailure.Failed("The image API returned no images");
        }

        if (data.GetArrayLength() > requestedCount)
        {
            return ImageModelFailure.Failed("The image API returned more images than requested");
        }

        var images = new List<GeneratedImage>(data.GetArrayLength());
        foreach (var item in data.EnumerateArray())
        {
            var bytes = DecodeImage(item);
            if (bytes is null) return ImageFailure(item);
            images.Add(new(bytes, MediaTypeOf(bytes)));
        }

        return new GeneratedImages(images.AsReadOnly(), call.Model, call.ProviderId, ReadUsage(body));
    }

    static byte[]? DecodeImage(JsonElement item)
    {
        if (!TryGetProperty(item, "b64_json", JsonValueKind.String, out var encoded)) return null;

        if (EncodedImageLength(encoded) > MaxEncodedImageLength) return null;
        return encoded.TryGetBytesFromBase64(out var bytes) && bytes.Length is > 0 and <= MaxDecodedImageBytes ? bytes : null;
    }

    static int EncodedImageLength(JsonElement encoded)
    {
        // Skip the quotes. Only escaped data needs to be materialized to find its base64 length.
        var raw = JsonMarshal.GetRawUtf8Value(encoded)[1..^1];
        return raw.Contains((byte)'\\') ? encoded.GetString()!.Length : raw.Length;
    }

    static ImageModelFailure ImageFailure(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && !item.TryGetProperty("b64_json", out _) && item.TryGetProperty("url", out _)
            ? ImageModelFailure.Failed("The image API returned a URL instead of image bytes; it was not fetched")
            : ImageModelFailure.Failed("The image API returned missing or invalid base64 image bytes");

    static LanguageModelUsage? ReadUsage(JsonElement body) =>
        TryGetProperty(body, "usage", JsonValueKind.Object, out var usage)
            ? new(new Usage.InputTokens(TokenCount(usage, "input_tokens")), new Usage.OutputTokens(TokenCount(usage, "output_tokens")))
            : null;

    static long TokenCount(JsonElement usage, string name) =>
        TryGetProperty(usage, name, JsonValueKind.Number, out var value) && value.TryGetInt64(out var count) ? count : 0;

    static bool TryGetProperty(JsonElement element, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value) && value.ValueKind == kind;
    }
}
