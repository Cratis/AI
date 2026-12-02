// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Providers;

static class BoundCredentialFixtures
{
    internal static IServiceProvider Policy(Func<Uri, bool>? allows = null)
    {
        var policy = Substitute.For<IServiceProvider, IKeyedServiceProvider>();
        ((IKeyedServiceProvider)policy).GetRequiredKeyedService(typeof(Func<Uri, bool>), OutboundHttpRegistration.Name)
            .Returns(allows ?? (_ => true));
        return policy;
    }

    internal static IEventStore Store(ConfiguredAIProvider? current)
    {
        var store = Substitute.For<IEventStore>();
        store.ReadModels.GetInstanceById<ConfiguredAIProvider>(Arg.Any<ReadModelKey>()).Returns(current!);
        store.EventLog.GetTailSequenceNumber(Arg.Any<EventSourceId>()).Returns(new EventSequenceNumber(17));
        return store;
    }

    internal static ConfiguredAIProvider AsBound(this ConfiguredAIProvider provider)
    {
        var subscription = provider.StoredApiKey.Value.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal) ||
            provider.StoredApiKey.Value.AsSpan().TrimStart().StartsWith("sk-ant-oat", StringComparison.Ordinal);
        var destination = provider.Type switch
        {
            AIProviderType.OpenAI or AIProviderType.OpenAICodex when subscription => "https://chatgpt.com",
            AIProviderType.OpenAI => "https://api.openai.com",
            AIProviderType.Anthropic => "https://api.anthropic.com",
            AIProviderType.ZAI when provider.Endpoint == AIProviderEndpoint.NotSet => "https://api.z.ai",
            _ => provider.Endpoint.Value
        };
        var usage = provider.Type switch
        {
            AIProviderType.OpenAI => "OpenAI|Usage|https://api.openai.com:443",
            AIProviderType.Anthropic => "Anthropic|Usage|https://api.anthropic.com:443",
            _ => string.Empty
        };
        var kind = subscription ? "Subscription" : provider.StoredApiKey == AIProviderApiKey.NotSet ? "Keyless" : "ApiKey";
        return provider with
        {
            CompletionCredentialBinding = $"{provider.Type}|{kind}|{CredentialBinding.CanonicalOrigin(destination)}",
            UsageCredentialBinding = usage
        };
    }
}
