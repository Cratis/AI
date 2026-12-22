// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Removing;
using Cratis.Arc.Authorization;

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// Read model for the Claude subscription sign-in a provider is waiting on: what redeems the code Anthropic
/// shows once somebody has signed in.
/// <para>
/// It is <c language="csharp">[Passive]</c>, computed on demand from the provider's own stream, so whichever
/// replica receives the pasted code reads the offer another replica made - and reads it whole, because a
/// passive read by key cannot lag the event it is built from. Nothing about it is held in a process.
/// </para>
/// </summary>
/// <param name="Id">The provider being signed in.</param>
/// <param name="Verifier">The PKCE verifier that redeems the code.</param>
/// <param name="State">The state Anthropic echoes back with the code, which ties a code to this offer.</param>
/// <param name="ExpiresAt">When the offer stops being redeemable.</param>
[ReadModel]
[Authorize(Policy = AIManagementPolicy.Name)]
[Passive]
[FromEvent<ClaudeSubscriptionSignInOffered>]
[RemovedWith<ClaudeSubscriptionSignedIn>]
[RemovedWith<AIProviderRemoved>]
public record PendingClaudeSubscriptionSignIn(AIProviderId Id, ClaudeSignInVerifier Verifier, string State, DateTimeOffset ExpiresAt);
