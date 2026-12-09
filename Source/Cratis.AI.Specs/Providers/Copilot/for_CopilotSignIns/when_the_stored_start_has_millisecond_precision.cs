// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.Copilot.for_CopilotSignIns;

public class when_the_stored_start_has_millisecond_precision : given.a_sign_in
{
    void Establish()
    {
        var expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(_authorization.ExpiresAt.ToUnixTimeMilliseconds());
        _authorization = _authorization with { ExpiresAt = expiresAt.AddTicks(1) };
        _persistStart = started => ((CopilotSignInStarted)started) with { ExpiresAt = expiresAt };
    }

    Task Because() => SignIn();

    [Fact] void should_connect_the_provider() => _events.Select(item => item.Event).OfType<CopilotProviderConnected>().Single().ShouldEqual(new CopilotProviderConnected(_credential, null));
    [Fact] void should_complete_the_sign_in() => _events.Select(item => item.Event).OfType<CopilotSignInCompleted>().Count().ShouldEqual(1);
}
