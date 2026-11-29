namespace Statnice.Application.Chat;

/// <summary>Vector search over the chunks of the ready documents.</summary>
public interface IPassageSearch
{
    /// <summary>The <paramref name="limit"/> chunks closest to the embedding by cosine distance, closest first.</summary>
    Task<IReadOnlyList<RetrievedPassage>> FindSimilarAsync(
        ReadOnlyMemory<float> embedding, int limit, CancellationToken cancellationToken);
}
