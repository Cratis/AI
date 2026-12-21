// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_building_a_generation_payload;

public class and_the_model_is_gpt_image : Specification
{
    JsonObject _payload;

    void Because() => _payload = OpenAIImagesProtocol.BuildGenerationPayload(new(
        "A landscape", ImageSize.Square, 2, new(AIProviderId.New(), AIProviderType.OpenAI, AIProviderApiKey.NotSet), "gpt-image-1"));

    [Fact] void should_omit_the_unsupported_response_format() => _payload.ContainsKey("response_format").ShouldBeFalse();
}
