// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.Monads;

namespace Cratis.AI.Providers;

/// <summary>Finds an image model in a provider's discovered catalog.</summary>
internal static class ImageModelResolution
{
    static readonly string[] _preference = ["gpt-image-1", "gpt-image", "dall-e-3", "dall-e-2"];

    /// <summary>Finds the preferred model that supports the requested operation.</summary>
    /// <param name="provider">The configured provider.</param>
    /// <param name="forEditing">Whether the model must support editing.</param>
    /// <returns>The selected model, or none when the catalog has no suitable model.</returns>
    internal static Option<ModelName> For(ConfiguredAIProvider provider, bool forEditing)
    {
        var model = provider.AvailableModels
            .Where(model => AIModelCapabilities.For(model).Contains(AIModelCapability.ImageGeneration) &&
                (!forEditing || !model.Value.Contains("dall-e-3", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(model => Rank(model.Value))
            .ThenBy(model => model.Value.Length)
            .ThenBy(model => model.Value, StringComparer.Ordinal)
            .FirstOrDefault();
        return model is null ? Option<ModelName>.None() : (Option<ModelName>)model;
    }

    static int Rank(string model)
    {
        if (string.Equals(model, _preference[0], StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        var index = Array.FindIndex(_preference, marker => model.Contains(marker, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? _preference.Length : index;
    }
}
