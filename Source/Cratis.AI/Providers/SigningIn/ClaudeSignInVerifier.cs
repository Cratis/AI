// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// The PKCE verifier that redeems the code from a Claude subscription sign-in.
/// </summary>
/// <remarks>
/// It is a secret for the few minutes it takes somebody to sign in, and worthless after that: Anthropic accepts a
/// code once and only shortly after it was issued. It is recorded so that any replica can redeem the code, and
/// <c language="csharp">[Encrypted]</c> keeps it out of the event log in the clear, in the same namespace scope as
/// <see cref="AIProviderApiKey"/>.
/// </remarks>
/// <param name="Value">The underlying value.</param>
[NotAudited]
[Encrypted(EncryptionScope.Namespace)]
public record ClaudeSignInVerifier(string Value) : ConceptAs<string>(Value)
{
    /// <summary>
    /// Gets whether Chronicle released the value, rather than leaving its encrypted envelope.
    /// </summary>
    public bool IsReleased => !Value.TrimStart().StartsWith("enc:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Implicitly convert from <see cref="string"/> to <see cref="ClaudeSignInVerifier"/>.
    /// </summary>
    /// <param name="value">The value to convert from.</param>
    public static implicit operator ClaudeSignInVerifier(string value) => new(value);
}
