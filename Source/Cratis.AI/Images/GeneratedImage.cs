// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Images;

/// <summary>An image returned by a generation or editing request.</summary>
/// <param name="Data">The encoded image bytes, not a URL or base64 text.</param>
/// <param name="MediaType">The IANA media type of the bytes.</param>
public record GeneratedImage(ReadOnlyMemory<byte> Data, string MediaType);
