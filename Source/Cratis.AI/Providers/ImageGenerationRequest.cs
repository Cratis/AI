// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Images;

namespace Cratis.AI.Providers;

/// <summary>An image generation request resolved to a specific provider and model.</summary>
/// <param name="Prompt">What to depict.</param>
/// <param name="Size">The requested dimensions.</param>
/// <param name="Count">The number of images to generate.</param>
/// <param name="Provider">The configured provider.</param>
/// <param name="Model">The selected model.</param>
public record ImageGenerationRequest(string Prompt, ImageSize Size, int Count, ConfiguredAIProvider Provider, ModelName Model);
