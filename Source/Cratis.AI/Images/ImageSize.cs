// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Images;

/// <summary>The requested dimensions of an image, in pixels.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public record ImageSize(int Width, int Height)
{
    /// <summary>A 1024 by 1024 pixel image.</summary>
    public static readonly ImageSize Square = new(1024, 1024);

    /// <inheritdoc/>
    public override string ToString() => $"{Width}x{Height}";
}
