// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.given;

public class an_openai_provider_with_an_image_model : all_dependencies
{
    protected readonly AIProviderId _provider = AIProviderId.New();

    void Establish()
    {
        AgentUses(_provider);
        ProviderOffers(_provider, AIProviderType.OpenAI, "gpt-image-1", "dall-e-3", "gpt-image-1-mini");
    }
}
