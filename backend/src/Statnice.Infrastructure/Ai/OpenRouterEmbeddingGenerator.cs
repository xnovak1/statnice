using Microsoft.Extensions.AI;
using Statnice.Application.Usage;
using EmbeddingClient = OpenAI.Embeddings.EmbeddingClient;
using EmbeddingTokenUsage = OpenAI.Embeddings.EmbeddingTokenUsage;

namespace Statnice.Infrastructure.Ai;

/// <summary>
/// Embeddings from OpenRouter through the OpenAI SDK's <see cref="EmbeddingClient"/>, passing on what OpenRouter
/// charged for each request (see <see cref="ProviderCost"/>). Microsoft.Extensions.AI's own embedding adapter
/// keeps neither the cost nor the SDK's response, so this adapter calls the SDK itself and reads the
/// <c>cost</c> from the response's <see cref="EmbeddingTokenUsage"/> with <see cref="OpenRouterUsage"/>.
/// </summary>
internal sealed class OpenRouterEmbeddingGenerator(EmbeddingClient client, Uri endpoint, string model)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly EmbeddingGeneratorMetadata _metadata = new("openrouter", endpoint, model);

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = new OpenAI.Embeddings.EmbeddingGenerationOptions { Dimensions = options?.Dimensions };
        var collection = (await client.GenerateEmbeddingsAsync([.. values], request, cancellationToken)).Value;
        var embeddings = new GeneratedEmbeddings<Embedding<float>>(collection
            .OrderBy(e => e.Index)
            .Select(e => new Embedding<float>(e.ToFloats()) { ModelId = collection.Model }))
        {
            Usage = new UsageDetails
            {
                InputTokenCount = collection.Usage.InputTokenCount,
                TotalTokenCount = collection.Usage.TotalTokenCount,
            },
        };
        if (OpenRouterUsage.ReadCost(collection.Usage) is { } cost)
        {
            embeddings.AdditionalProperties = new() { [ProviderCost.PropertyName] = cost };
        }

        return embeddings;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(EmbeddingGeneratorMetadata) ? _metadata
        : serviceType == typeof(EmbeddingClient) ? client
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }
}
