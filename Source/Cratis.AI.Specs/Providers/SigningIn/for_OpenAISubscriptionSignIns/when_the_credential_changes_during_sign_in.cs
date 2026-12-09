// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_OpenAISubscriptionSignIns;

public class when_the_credential_changes_during_sign_in : given.a_sign_in
{
    void Establish() => _changeCredential = true;

    Task Because() => SignIn();

    [Fact] void should_fail_the_attempt_without_overwriting_the_new_credential() =>
        _events.Single().Event.ShouldBeOfExactType<OpenAISubscriptionSignInFailed>();
}
