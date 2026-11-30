using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Statnice.Application.Usage;

namespace Statnice.Api.Tests;

/// <summary>
/// Stands in for OpenRouter at the chat port: records every prompt it receives and streams
/// <see cref="Answer"/> back in the given pieces, the last of them reporting <see cref="Cost"/> like the real adapter, or
/// returns it in one piece when the response is not streamed (the quiz).
/// </summary>
public sealed class FakeChatClient(string modelId) : IChatClient
{
    private readonly ChatClientMetadata _metadata = new("fake", null, modelId);

    /// <summary>Every prompt the client was sent, in order.</summary>
    public ConcurrentQueue<IReadOnlyList<ChatMessage>> Prompts { get; } = new();

    /// <summary>The pieces the answer streams in.</summary>
    public IReadOnlyList<string> Answer { get; set; } = ["An answer."];

    /// <summary>What the answer costs, reported with its last piece; <c>null</c> reports no cost.</summary>
    public decimal? Cost { get; set; } = 0m;

    /// <summary>When set, the call fails with this exception, like an unavailable provider.</summary>
    public Exception? Failure { get; set; }

    /// <summary>When set, the stream fails with <see cref="Failure"/> only after this many pieces.</summary>
    public int? FailAfter { get; set; }

    /// <summary>When set, the stream stops after this many pieces and waits until it is cancelled, like a slow answer.</summary>
    public int? StallAfter { get; set; }

    /// <summary>The single prompt sent so far.</summary>
    public IReadOnlyList<ChatMessage> Prompt => Assert.Single(Prompts);

    /// <summary>The options of every call, in the order of <see cref="Prompts"/>.</summary>
    public ConcurrentQueue<ChatOptions?> Options { get; } = new();

    /// <summary>A response that is not streamed: <see cref="Answer"/> in one piece, reporting <see cref="Cost"/>.</summary>
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Prompts.Enqueue([.. messages]);
        Options.Enqueue(options);
        if (Failure is not null)
        {
            throw Failure;
        }

        await Task.Yield();
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Concat(Answer))) { ModelId = modelId };
        if (Cost is { } cost)
        {
            response.AdditionalProperties = new() { [ProviderCost.PropertyName] = cost };
        }

        return response;
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Prompts.Enqueue([.. messages]);
        Options.Enqueue(options);
        if (Failure is not null && FailAfter is null)
        {
            throw Failure;
        }

        var sent = 0;
        foreach (var piece in Answer)
        {
            if (Failure is not null && sent == FailAfter)
            {
                throw Failure;
            }

            if (sent == StallAfter)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            await Task.Yield();
            sent++;
            var update = new ChatResponseUpdate(ChatRole.Assistant, piece) { ModelId = modelId };
            if (sent == Answer.Count && Cost is { } cost)
            {
                update.AdditionalProperties = new() { [ProviderCost.PropertyName] = cost };
            }

            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType == typeof(ChatClientMetadata) ? _metadata
        : serviceKey is null && serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }
}
