// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;

namespace Cratis.AI.Providers;

/// <summary>An image editing request resolved to a specific provider and model.</summary>
/// <param name="Image">The encoded input image and media type.</param>
/// <param name="Prompt">What to change.</param>
/// <param name="Size">The requested output dimensions.</param>
/// <param name="Provider">The configured provider.</param>
/// <param name="Model">The selected model.</param>
public record ImageEditRequest(LanguageModelImage Image, string Prompt, ImageSize Size, ConfiguredAIProvider Provider, ModelName Model);
