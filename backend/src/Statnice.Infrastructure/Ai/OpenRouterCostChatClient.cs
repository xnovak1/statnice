using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Statnice.Application.Usage;
using ChatCompletion = OpenAI.Chat.ChatCompletion;
using ChatTokenUsage = OpenAI.Chat.ChatTokenUsage;

namespace Statnice.Infrastructure.Ai;

/// <summary>
/// Passes on what OpenRouter charged for an answer (see <see cref="ProviderCost"/>). The OpenAI SDK asks for
/// the usage of a streamed answer (<c>stream_options.include_usage</c>), which arrives in its last chunk;
/// Microsoft.Extensions.AI turns it into a <see cref="UsageContent"/> whose raw representation is the SDK's
/// <see cref="ChatTokenUsage"/>, from which <see cref="OpenRouterUsage"/> reads the <c>cost</c>.
/// </summary>
internal sealed class OpenRouterCostChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        if (response.RawRepresentation is ChatCompletion { Usage: var usage } && OpenRouterUsage.ReadCost(usage) is { } cost)
        {
            (response.AdditionalProperties ??= [])[ProviderCost.PropertyName] = cost;
        }

        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            var usage = update.Contents.OfType<UsageContent>().Select(u => u.RawRepresentation).OfType<ChatTokenUsage>().FirstOrDefault();
            if (OpenRouterUsage.ReadCost(usage) is { } cost)
            {
                (update.AdditionalProperties ??= [])[ProviderCost.PropertyName] = cost;
            }

            yield return update;
        }
    }
}
