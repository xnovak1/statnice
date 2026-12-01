using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using Statnice.Application.Usage;

namespace Statnice.Api.Tests;

/// <summary>
/// Stands in for OpenRouter at the embedding port. Deterministic: each word adds to one dimension
/// picked by a stable hash, so texts sharing words get similar vectors. Each call reports
/// <see cref="CostPerCall"/> like the real adapter.
/// </summary>
public sealed class FakeEmbeddingGenerator(string modelId) : IEmbeddingGenerator<string, Embedding<float>>
{
    public const int Dimensions = 1536;

    private readonly EmbeddingGeneratorMetadata _metadata = new("fake", null, modelId, Dimensions);

    /// <summary>Every text the generator was asked to embed, in order.</summary>
    public ConcurrentQueue<string> Inputs { get; } = new();

    /// <summary>What each call costs, whatever it embeds; <c>null</c> reports no cost.</summary>
    public decimal? CostPerCall { get; set; } = 0m;

    /// <summary>When set, every call fails with this exception, like an unavailable provider.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Exceptions the next calls fail with, one per call, like a provider that is down for a while.</summary>
    public ConcurrentQueue<Exception> Failures { get; } = new();

    /// <summary>When set, every call waits for it to be released (or cancelled), like a slow provider.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>Which calls <see cref="Gate"/> holds: those embedding a text that matches; every call by default.</summary>
    public Func<string, bool> Gated { get; set; } = _ => true;

    /// <summary>Completed when the first call starts.</summary>
    public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        Called.TrySetResult();
        if (Gate is { } gate && values.Any(Gated))
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }

        var embeddings = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var value in values)
        {
            Inputs.Enqueue(value);
            embeddings.Add(new Embedding<float>(Embed(value)) { ModelId = modelId });
        }

        if (CostPerCall is { } cost)
        {
            embeddings.AdditionalProperties = new() { [ProviderCost.PropertyName] = cost };
        }

        return embeddings;
    }

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (var word in text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            vector[StableHash(word.ToUpperInvariant()) % Dimensions] += 1;
        }

        var length = MathF.Sqrt(vector.Sum(v => v * v));
        return length == 0 ? vector : [.. vector.Select(v => v / length)];
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType == typeof(EmbeddingGeneratorMetadata) ? _metadata
        : serviceKey is null && serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }

    /// <summary>FNV-1a, which unlike <see cref="string.GetHashCode()"/> is the same in every run.</summary>
    private static int StableHash(string text)
    {
        var hash = 2166136261;
        foreach (var c in text)
        {
            hash = (hash ^ c) * 16777619;
        }

        return (int)(hash & 0x7FFFFFFF);
    }
}
