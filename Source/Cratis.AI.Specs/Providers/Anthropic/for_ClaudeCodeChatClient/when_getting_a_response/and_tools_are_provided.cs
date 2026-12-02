// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Providers.Anthropic.for_ClaudeCodeChatClient.when_getting_a_response;

[Collection(ClaudeCodeMcpServerCollection.Name)]
public class and_tools_are_provided : given.a_substitute_process
{
    Uri _serverEndpoint = null!;
    ProcessStartInfo _startInfo = null!;
    ChatResponse _response = null!;
    string? _argument;
    string? _toolResult;

    void Establish() => _process.Run(Arg.Any<ProcessStartInfo>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
        .Returns(call => RunChild(call.Arg<ProcessStartInfo>()));

    async Task Because()
    {
        var tool = AIFunctionFactory.Create(
            (string text) =>
            {
                _argument = text;
                return $"echo:{text}";
            },
            "echo",
            "Echoes text.");
        _response = await _client.GetResponseAsync(_messages, new ChatOptions { Tools = [tool] });
    }

    [Fact] void should_answer() => _response.Text.ShouldEqual("done");
    [Fact] void should_route_arguments_to_the_callers_real_function() => _argument.ShouldEqual("hello");
    [Fact] void should_return_the_function_result_to_the_child() => _toolResult.ShouldEqual("echo:hello");
    [Fact] void should_allow_that_tool_by_name() => _startInfo.ArgumentList.ShouldContain("--allowedTools");
    [Fact] void should_remove_the_temporary_working_directory_afterwards() => Directory.Exists(_startInfo.WorkingDirectory).ShouldBeFalse();

    [Fact] void should_configure_only_the_loopback_mcp_server() => _serverEndpoint.Host.ShouldEqual("127.0.0.1");
    [Fact] void should_disable_builtin_tools() => _startInfo.ArgumentList[_startInfo.ArgumentList.IndexOf("--tools") + 1].ShouldEqual(string.Empty);
    [Fact] void should_ignore_setting_sources() => _startInfo.ArgumentList[_startInfo.ArgumentList.IndexOf("--setting-sources") + 1].ShouldEqual(string.Empty);
    [Fact] void should_disable_hooks() => _startInfo.ArgumentList.ShouldContain("{\"disableAllHooks\":true}");
    [Fact] void should_restrict_mcp_to_the_configured_server() => _startInfo.ArgumentList.ShouldContain("--strict-mcp-config");
    [Fact] void should_clear_the_child_environment() => _startInfo.Environment.Keys.ToHashSet().SetEquals(
        ["PATH", "HOME", "CLAUDE_CONFIG_DIR", "CLAUDE_CODE_OAUTH_TOKEN", "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"]).ShouldBeTrue();

    async IAsyncEnumerable<string> RunChild(ProcessStartInfo info)
    {
        _startInfo = info;
        using var config = JsonDocument.Parse(await File.ReadAllTextAsync(info.ArgumentList[info.ArgumentList.IndexOf("--mcp-config") + 1]));
        var server = config.RootElement.GetProperty("mcpServers").EnumerateObject().Single().Value;
        _serverEndpoint = new Uri(server.GetProperty("url").GetString()!);
        if (_serverEndpoint.Host != "127.0.0.1")
        {
            throw new InvalidOperationException("The fake child only talks to the loopback server.");
        }
        using var http = new HttpClient();
        http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", server.GetProperty("headers").GetProperty("Authorization").GetString());
        using var initialize = await http.PostAsJsonAsync(_serverEndpoint, new
        {
            jsonrpc = "2.0", id = 1, method = "initialize",
            @params = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "child", version = "1" } },
        });
        initialize.EnsureSuccessStatusCode();
        yield return """{"type":"system","subtype":"init","session_id":"session-1","mcp_servers":[{"name":"cratis","status":"connected"}]}""";
        using var response = await http.PostAsJsonAsync(_serverEndpoint, new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = "echo", arguments = new { text = "hello" } } });
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        _toolResult = result.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
        yield return """{"type":"result","subtype":"success","is_error":false,"session_id":"session-1","result":"done"}""";
    }
}
