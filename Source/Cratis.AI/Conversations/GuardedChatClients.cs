// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Runtime.CompilerServices;
using Anthropic.Exceptions;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.DependencyInjection;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Cratis.AI.Conversations;

/// <summary>Builds conversational SDK clients over the checked direct handler.</summary>
/// <param name="egress">The application provider authority.</param>
/// <param name="claude">Runs permitted Claude Code turns.</param>
[IgnoreConvention]
internal sealed class GuardedChatClients(ProviderEgress egress, IClaudeCodeStreamingProcess claude) : IProviderChatClientFactory
{
    static readonly TimeSpan _networkTimeout = TimeSpan.FromMinutes(20);

    /// <inheritdoc/>
    public bool CanServe(ConfiguredAIProvider provider, ModelName model) =>
        AIChatClientFactory.CanServe(provider.Type, provider.ApiKey, provider.Endpoint, model);

    /// <inheritdoc/>
    public Task<IChatClient?> Create(ConfiguredAIProvider provider, ModelName model)
    {
        var slot = egress.SlotFor(provider, CredentialPurpose.Completion);
        if (provider.Type == AIProviderType.Anthropic && AnthropicCredential.IsOAuthToken(provider.ApiKey))
        {
            return Task.FromResult<IChatClient?>(new ClaudeCodeChatClient(claude, AnthropicCredential.Normalize(provider.ApiKey), model.Value)
            {
                UseVendorDefaults = true,
                CheckEgress = () => egress.RequireSubprocess(provider.Type, ClaudeCodeCompletion.VendorOrigin, slot)
            });
        }

        return Task.FromResult<IChatClient?>(provider.Type switch
        {
            AIProviderType.Anthropic => WithTransport(provider, slot, ClaudeCodeCompletion.VendorOrigin, http => AIChatClientFactory.AnthropicSdkChat(model.Value, provider.ApiKey, http)),
            AIProviderType.OpenAI => WithTransport(provider, slot, new("https://api.openai.com"), http => OpenAIChat(provider, model, null, http)),
            AIProviderType.AzureOpenAI => OpenAIAt(provider, model, slot, AIChatClientFactory.NormalizeAzureOpenAIEndpoint(provider.Endpoint.Value)),
            AIProviderType.OpenAICompatible => OpenAIAt(provider, model, slot, AIChatClientFactory.NormalizeOpenAICompatibleEndpoint(provider.Endpoint.Value)),
            _ => null
        });
    }

    static IChatClient OpenAIChat(ConfiguredAIProvider provider, ModelName model, Uri? endpoint, HttpClient http)
    {
        var compatible = provider.Type == AIProviderType.OpenAICompatible;
        var credential = new ApiKeyCredential(compatible && string.IsNullOrWhiteSpace(provider.ApiKey.Value) ? "no-key" : provider.ApiKey.ForUse());
        var transport = new HttpClientPipelineTransport(http);
        return compatible
            ? new OpenAI.Chat.ChatClient(model.Value, credential, new OpenAIClientOptions
            {
                Endpoint = endpoint,
                NetworkTimeout = _networkTimeout,
                Transport = transport
            }).AsIChatClient()
            : AIChatClientFactory.OpenAIChat(model.Value, credential, endpoint, transport);
    }

    OwnedTransportChatClient OpenAIAt(ConfiguredAIProvider provider, ModelName model, CredentialSlot? slot, Uri endpoint) =>
        WithTransport(provider, slot, endpoint, http => OpenAIChat(provider, model, endpoint, http));

    OwnedTransportChatClient WithTransport(ConfiguredAIProvider provider, CredentialSlot? slot, Uri target, Func<HttpClient, IChatClient> build)
    {
        HttpClient? http = null;
        try
        {
            http = egress.CreateClient(provider, target, slot, !string.IsNullOrWhiteSpace(provider.ApiKey.Value), useSdkDeadline: true);
            var owner = new OwnedTransportChatClient(build(http), http);
            http = null;
            return owner;
        }
        finally
        {
            http?.Dispose();
        }
    }

    sealed class OwnedTransportChatClient(IChatClient inner, HttpClient http) : DelegatingChatClient(inner)
    {
        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            try
            {
                return await base.GetResponseAsync(messages, options, cancellationToken);
            }
            catch (Exception exception) when (IsProviderFailure(exception))
            {
                throw Redact(exception);
            }
        }

        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await using var updates = base.GetStreamingResponseAsync(messages, options, cancellationToken).GetAsyncEnumerator(cancellationToken);
            while (await MoveNext(updates))
            {
                yield return updates.Current;
            }
        }

        static bool IsProviderFailure(Exception exception) => exception is AnthropicException or ClientResultException or HttpRequestException;

        static HttpRequestException Redact(Exception exception)
        {
            var status = exception switch
            {
                AnthropicApiException anthropic => (HttpStatusCode?)anthropic.StatusCode,
                ClientResultException { Status: > 0 } client => (HttpStatusCode)client.Status,
                HttpRequestException http => http.StatusCode,
                _ => null
            };
            var message = status is null ? "Provider request failed." : $"Provider request failed (HTTP {(int)status}).";
            return new HttpRequestException(message, null, status);
        }

        static async ValueTask<bool> MoveNext(IAsyncEnumerator<ChatResponseUpdate> updates)
        {
            try
            {
                return await updates.MoveNextAsync();
            }
            catch (Exception exception) when (IsProviderFailure(exception))
            {
                throw Redact(exception);
            }
        }

        protected override void Dispose(bool disposing)
        {
            try
            {
                base.Dispose(disposing);
            }
            finally
            {
                if (disposing)
                {
                    http.Dispose();
                }
            }
        }
    }
}
