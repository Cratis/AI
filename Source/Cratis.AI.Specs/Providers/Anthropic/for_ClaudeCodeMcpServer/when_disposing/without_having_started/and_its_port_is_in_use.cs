// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net.Sockets;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeCodeMcpServer.when_disposing.without_having_started;

[Collection(ClaudeCodeMcpServerCollection.Name)]
public class and_its_port_is_in_use : Specification
{
    ClaudeCodeMcpServer _server = null!;
    TcpListener _occupant = null!;
    Exception? _error;

    async Task Establish() => (_server, _occupant) = await given.OccupiedServerPort.CreateWithTcpListener();

    async Task Because() => _error = await Catch.Exception(async () => await _server.DisposeAsync());

    [Fact] void should_not_touch_the_port() => _error.ShouldBeNull();

    void Destroy() => _occupant.Dispose();
}
