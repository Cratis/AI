// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.Monads;

namespace Cratis.AI.Providers;

/// <summary>The optional image generation and editing surface of an AI provider client.</summary>
public interface IAIProviderImageGenerationClient
{
    /// <summary>Generates images at the configured provider.</summary>
    /// <param name="request">The prompt, dimensions, count, provider and model.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The generated images or the reason the request failed.</returns>
    Task<Result<GeneratedImages, ImageModelFailure>> Generate(ImageGenerationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Edits an image at the configured provider.</summary>
    /// <param name="request">The input image, prompt, dimensions, provider and model.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The edited image or the reason the request failed.</returns>
    Task<Result<GeneratedImages, ImageModelFailure>> Edit(ImageEditRequest request, CancellationToken cancellationToken = default);
}
