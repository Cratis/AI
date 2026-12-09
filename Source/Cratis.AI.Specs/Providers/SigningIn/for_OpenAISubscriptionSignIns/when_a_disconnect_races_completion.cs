// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_OpenAISubscriptionSignIns;

public class when_a_disconnect_races_completion : given.a_sign_in
{
    void Establish() => _disconnectBeforeCompletion = true;

    Task Because() => SignIn();

    [Fact] void should_end_the_attempt_without_undoing_the_disconnect() =>
        _events.Single().Event.ShouldBeOfExactType<OpenAISubscriptionSignInFailed>();
}
