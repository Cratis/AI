// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.for_AIProviderCapabilities.when_describing_a_provider_type;

public class and_it_is_an_image_capable_vendor
{
    [Theory]
    [InlineData(AIProviderType.OpenAI, true)]
    [InlineData(AIProviderType.AzureOpenAI, true)]
    [InlineData(AIProviderType.OpenAICompatible, true)]
    [InlineData(AIProviderType.Anthropic, false)]
    public void should_advertise_image_support_only_for_supported_vendors(AIProviderType vendor, bool supported) =>
        AIProviderCapabilities.Supports(vendor, AIProviderCapability.ImageGeneration).ShouldEqual(supported);
}
