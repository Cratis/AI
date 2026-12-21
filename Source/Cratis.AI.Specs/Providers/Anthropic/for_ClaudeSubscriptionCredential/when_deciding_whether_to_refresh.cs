// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.Anthropic.for_ClaudeSubscriptionCredential;

/// <summary>
/// A worker gets only the access token and cannot refresh it, so a token is replaced while it still
/// has hours to run rather than the half hour the general margin allows.
/// </summary>
public class when_deciding_whether_to_refresh : Specification
{
    static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    static readonly TimeSpan _margin = TimeSpan.FromMinutes(30);

    static ClaudeSubscriptionCredential ExpiringIn(TimeSpan remaining) => new("a", "r", _now.Add(remaining).ToUnixTimeMilliseconds());

    [Fact] void should_refresh_one_with_two_hours_left() => ExpiringIn(TimeSpan.FromHours(2)).NeedsRefresh(_margin, _now).ShouldBeTrue();
    [Fact] void should_keep_one_with_seven_hours_left() => ExpiringIn(TimeSpan.FromHours(7)).NeedsRefresh(_margin, _now).ShouldBeFalse();
    [Fact] void should_honour_a_margin_longer_than_its_own() => ExpiringIn(TimeSpan.FromHours(7)).NeedsRefresh(TimeSpan.FromHours(8), _now).ShouldBeTrue();
}
