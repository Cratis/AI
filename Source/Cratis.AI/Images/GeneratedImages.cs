// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers;

namespace Cratis.AI.Images;

/// <summary>The images and attribution produced by a successful request.</summary>
/// <param name="Images">The generated or edited images.</param>
/// <param name="Model">The model that served the request.</param>
/// <param name="Provider">The configured provider that served the request.</param>
/// <param name="Usage">The token usage, when the provider reports it.</param>
public record GeneratedImages(IReadOnlyList<GeneratedImage> Images, ModelName Model, AIProviderId Provider, LanguageModelUsage? Usage);
