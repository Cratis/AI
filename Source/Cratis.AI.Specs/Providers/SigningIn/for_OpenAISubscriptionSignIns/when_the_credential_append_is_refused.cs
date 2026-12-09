// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_OpenAISubscriptionSignIns;

public class when_the_credential_append_is_refused : given.a_sign_in
{
    void Establish() => _refuseCredentialAppend = true;

    Task Because() => SignIn();

    [Fact] void should_only_record_the_terminal_failure() => _events.Single().Event.ShouldBeOfExactType<OpenAISubscriptionSignInFailed>();
}
