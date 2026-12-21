// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.LanguageModels;

namespace Cratis.AI.Providers;

/// <summary>Validates the encoded image formats accepted by image generation and editing.</summary>
internal static class ImageFormats
{
    /// <summary>The maximum byte length of an edit input.</summary>
    internal const int MaxEditImageBytes = 50_000_000;

    static readonly string[] _editMediaTypes = ["image/png", "image/jpeg", "image/webp"];

    /// <summary>Finds what is wrong with an image submitted for editing.</summary>
    /// <param name="image">The submitted bytes and declared media type.</param>
    /// <returns>The reason the image cannot be uploaded, or null if it is valid.</returns>
    internal static string? FindEditProblem(LanguageModelImage image)
    {
        if (image.FindProblem() is { } problem) return problem;
        if (!_editMediaTypes.Contains(image.MediaType, StringComparer.OrdinalIgnoreCase)) return "Image edits accept image/png, image/jpeg or image/webp input";
        if (image.Data.Length > MaxEditImageBytes) return $"The edit image exceeds the {MaxEditImageBytes}-byte limit";
        return string.Equals(image.MediaType, MediaTypeOf(image.Data.Span), StringComparison.OrdinalIgnoreCase)
            ? null
            : "The edit image data does not match its media type";
    }

    /// <summary>Identifies a supported image type from its signature.</summary>
    /// <param name="bytes">The encoded image bytes.</param>
    /// <returns>The detected media type, or null when not recognized.</returns>
    internal static string? MediaTypeOf(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, ..] => "image/png",
        [0xff, 0xd8, 0xff, ..] => "image/jpeg",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => "image/webp",
        _ => null,
    };
}
