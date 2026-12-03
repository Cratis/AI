// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;

namespace Cratis.AI.Egress;

/// <summary>Identifies a credential use without carrying the credential itself.</summary>
/// <param name="Namespace">The authoritative tenant namespace.</param>
/// <param name="ProviderId">The stable provider or decision configuration identifier.</param>
/// <param name="ProviderType">The provider protocol that owns the slot.</param>
/// <param name="Purpose">The operation receiving the credential.</param>
/// <param name="CredentialKind">The kind of credential actually sent.</param>
internal readonly record struct CredentialSlot(string Namespace, string ProviderId, AIProviderType ProviderType, CredentialPurpose Purpose, CredentialKind CredentialKind);
