// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionCredential;

/// <summary>
/// The record has the shape Pi keeps in auth.json, so one copied from there reads as well as one a
/// sign-in recorded.
/// </summary>
public class when_reading_a_stored_credential : Specification
{
    ClaudeSubscriptionCredential? _record;
    ClaudeSubscriptionCredential? _token;
    ClaudeSubscriptionCredential? _incomplete;
    ClaudeSubscriptionCredential? _roundTripped;

    void Because()
    {
        _record = ClaudeSubscriptionCredential.TryParse(new("""{"type":"oauth","refresh":"sk-ant-ort01-r","access":"sk-ant-oat01-a","expires":1767225600000}"""));
        _token = ClaudeSubscriptionCredential.TryParse(new("sk-ant-oat01-setup-token"));
        _incomplete = ClaudeSubscriptionCredential.TryParse(new("""{"type":"oauth","access":"sk-ant-oat01-a"}"""));
        _roundTripped = ClaudeSubscriptionCredential.TryParse(_record!.ToApiKey());
    }

    [Fact] void should_read_the_access_token() => _record!.Access.ShouldEqual("sk-ant-oat01-a");
    [Fact] void should_read_the_refresh_token() => _record!.Refresh.ShouldEqual("sk-ant-ort01-r");
    [Fact] void should_read_the_expiry() => _record!.ExpiresAt.ShouldEqual(DateTimeOffset.FromUnixTimeMilliseconds(1767225600000));
    [Fact] void should_not_read_a_setup_token_as_a_sign_in() => _token.ShouldBeNull();
    [Fact] void should_not_read_a_record_without_a_refresh_token() => _incomplete.ShouldBeNull();
    [Fact] void should_store_what_it_reads() => _roundTripped.ShouldEqual(_record);
}
