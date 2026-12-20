// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_building_a_generation_payload;

public class and_the_model_is_dall_e : Specification
{
    JsonObject _payload;

    void Because() => _payload = OpenAIImagesProtocol.BuildGenerationPayload(new(
        "A landscape", ImageSize.Square, 2, new(AIProviderId.New(), AIProviderType.OpenAI, AIProviderApiKey.NotSet), "dall-e-3"));

    [Fact] void should_request_base64() => _payload["response_format"]!.GetValue<string>().ShouldEqual("b64_json");
    [Fact] void should_send_size() => _payload["size"]!.GetValue<string>().ShouldEqual("1024x1024");
    [Fact] void should_send_count() => _payload["n"]!.GetValue<int>().ShouldEqual(2);
}
