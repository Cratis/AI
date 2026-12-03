// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Egress;

/// <summary>Distinguishes credential kinds that can occupy the same provider slot.</summary>
internal enum CredentialKind
{
    /// <summary>A static API key.</summary>
    ApiKey,

    /// <summary>A vendor subscription credential.</summary>
    Subscription
}
