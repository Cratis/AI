// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Egress;

/// <summary>The operations for which a host can approve a credential slot.</summary>
internal enum CredentialPurpose
{
    /// <summary>Chat, generation or decision making.</summary>
    Completion,

    /// <summary>Model listing or provider probes.</summary>
    Listing,

    /// <summary>Usage and capacity reporting.</summary>
    Usage,

    /// <summary>Exchange or renewal of a vendor credential.</summary>
    Exchange
}
