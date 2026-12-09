// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.SigningIn;

namespace Cratis.AI.Providers.Copilot.for_CopilotSignIns;

public class when_a_newer_attempt_starts : given.a_sign_in
{
    void Establish() => _supersede = true;

    Task Because() => SignIn();

    [Fact] void should_end_only_the_superseded_attempt_without_writing_a_credential() =>
        _events.Single().Event.ShouldEqual(new ProviderDeviceSignInSuperseded(1));
}
