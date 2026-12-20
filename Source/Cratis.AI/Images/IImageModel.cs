// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.LanguageModels;
using Cratis.Monads;

namespace Cratis.AI.Images;

/// <summary>
/// Generates and edits images using the provider configured for a purpose.
/// </summary>
public interface IImageModel
{
    /// <summary>Generates images from a prompt.</summary>
    /// <param name="prompt">What to depict.</param>
    /// <param name="size">The requested dimensions.</param>
    /// <param name="count">The number of images to request, from one to ten.</param>
    /// <param name="purpose">The purpose used to select a provider and attribute usage.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The generated images or the reason the request could not be served.</returns>
    Task<Result<GeneratedImages, ImageModelFailure>> Generate(string prompt, ImageSize size, int count, LanguageModelPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Edits one image according to a prompt.</summary>
    /// <param name="image">The input image as encoded PNG, JPEG or WebP bytes.</param>
    /// <param name="prompt">What to change.</param>
    /// <param name="size">The requested output dimensions.</param>
    /// <param name="purpose">The purpose used to select a provider and attribute usage.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The edited image or the reason the request could not be served.</returns>
    Task<Result<GeneratedImages, ImageModelFailure>> Edit(LanguageModelImage image, string prompt, ImageSize size, LanguageModelPurpose purpose, CancellationToken cancellationToken = default);
}
