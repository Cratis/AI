// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.Routing;

/// <summary>Reads the model name used to route an unpinned request.</summary>
internal static class ModelRequestLookup
{
    /// <summary>Reads a single model name and rewinds the request body.</summary>
    /// <param name="context">The request context.</param>
    /// <param name="limit">The maximum number of bytes to inspect.</param>
    /// <returns>The model name, if valid, and whether the body exceeded the limit.</returns>
    public static async Task<(string? Model, bool TooLarge)> Read(HttpContext context, long limit)
    {
        if (context.Request.ContentLength > limit)
        {
            return (null, true);
        }

        context.Request.EnableBuffering(bufferThreshold: 1024 * 1024);
        var body = context.Request.Body;
        try
        {
            body.Position = 0;
            if (await ExceedsLimit(body, limit, context.RequestAborted))
            {
                return (null, true);
            }

            body.Position = 0;
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: context.RequestAborted);
            return (DecodeModelName(document.RootElement), false);
        }
        catch (JsonException)
        {
            return (null, false);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, true);
        }
        catch (IOException)
        {
            context.RequestAborted.ThrowIfCancellationRequested();
            return (null, false);
        }
        finally
        {
            body.Position = 0;
        }
    }

    static async Task<bool> ExceedsLimit(Stream body, long remaining, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        while (remaining >= 0)
        {
            var count = remaining < buffer.Length ? (int)remaining + 1 : buffer.Length;
            var read = await body.ReadAsync(buffer.AsMemory(0, count), cancellationToken);
            if (read == 0)
            {
                return false;
            }

            remaining -= read;
        }

        return true;
    }

    static string? DecodeModelName(JsonElement root)
    {
        try
        {
            return ReadModelName(root);
        }
        catch (InvalidOperationException)
        {
            // JsonDocument decodes property names and strings on demand.
            return null;
        }
    }

    static string? ReadModelName(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? name = null;
        foreach (var property in root.EnumerateObject())
        {
            if (!property.Name.Equals("model", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (name is not null || ReadName(property) is not { Length: > 0 } value)
            {
                return null;
            }

            name = value;
        }

        return name;
    }

    static string? ReadName(JsonProperty property) =>
        property.NameEquals("model") && property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
}
