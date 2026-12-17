// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.AvailableModels;

/// <summary>
/// What is known about a listed model's standing for the credential completions spend.
/// </summary>
/// <remarks>
/// A label derived when the catalog is read. Direct never probes a model to confirm it, so neither
/// listed value is an entitlement check, and neither says which credential read the catalog.
/// </remarks>
public enum ModelUsability
{
    /// <summary>
    /// The model is in the recorded catalog for this provider.
    /// </summary>
    Listed,

    /// <summary>
    /// Which credential read the catalog cannot be established from what is recorded - for example an
    /// Anthropic subscription token spends on completions but cannot list models, so the catalog came
    /// from another credential or from before the credential changed. The model is listed but not
    /// verified for the completion credential.
    /// </summary>
    Unknown,

    /// <summary>
    /// The row describes no model, so the question does not apply.
    /// </summary>
    NotApplicable
}
