// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers;

/// <summary>
/// Where the capabilities reported for a model came from.
/// </summary>
public enum ModelCapabilitySource
{
    /// <summary>
    /// Guessed from substrings of the model identifier - the last resort, because vendors do not publish capabilities.
    /// </summary>
    Inferred,

    /// <summary>
    /// Declared by the provider type itself, not sniffed from the model identifier.
    /// </summary>
    DeclaredByProviderType
}
