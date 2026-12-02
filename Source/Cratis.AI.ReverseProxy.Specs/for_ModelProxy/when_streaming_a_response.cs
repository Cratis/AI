// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_streaming_a_response : given.a_proxy_in_front_of_a_backend
{
    List<string> _lines;
    string _contentType;

    async Task Because()
    {
        _lines = [];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = Post("/ai/v1/chat/completions", """{"model":"llama3","stream":true}""", true, ("x-stream", "1"));
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        _contentType = response.Content.Headers.ContentType?.MediaType;
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
        while (await reader.ReadLineAsync(timeout.Token) is { } line)
        {
            if (line.Length > 0)
            {
                _lines.Add(line);

                // The backend won't finish until the caller has received the first event.
                _firstEventReceived.TrySetResult();
            }
        }
    }

    [Fact] void should_keep_the_event_stream_content_type() => _contentType.ShouldEqual("text/event-stream");
    [Fact] void should_deliver_every_event_in_order() => string.Join(',', _lines).ShouldEqual("data: one,data: two,data: [DONE]");
}
