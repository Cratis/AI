// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_OpenAISubscriptionSignIns;

public class when_the_credential_append_is_refused : given.a_sign_in
{
    void Establish() => _refuseCredentialAppend = true;

    Task Because() => CompleteSignIn();

    [Fact] void should_not_record_success_or_failure() => _events.ShouldBeEmpty();
}
