// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.AvailableModels;

/// <summary>
/// What is known about whether a listed model can be used with the credential completions spend.
/// </summary>
/// <remarks>
/// A label derived when the catalog is read. Direct never probes a model to confirm it, so neither
/// listed value is an entitlement check.
/// </remarks>
public enum ModelUsability
{
    /// <summary>
    /// The catalog was read with the credential completions use.
    /// </summary>
    Listed,

    /// <summary>
    /// The catalog was read with another credential than the one completions use - for example an
    /// Anthropic subscription token spends on completions while the usage reporting key read the
    /// catalog - so the model is listed but not verified for the completion credential.
    /// </summary>
    ListedWithOtherCredential,

    /// <summary>
    /// The row describes no model, so the question does not apply.
    /// </summary>
    NotApplicable
}
