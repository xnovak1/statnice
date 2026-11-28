namespace Statnice.Domain.Documents;

/// <summary>A searchable passage of a document, with where it is and its embedding.</summary>
public sealed class Chunk
{
    /// <summary>
    /// The embedding dimension is fixed (ADR-0002): the <c>vector</c> column and its HNSW index need one
    /// size. A model with another dimension needs a migration and a re-index.
    /// </summary>
    public const int EmbeddingDimension = 1536;

    public Chunk(Guid documentId, int index, string text, ChunkLocation location, ReadOnlyMemory<float> embedding)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(location);
        if (embedding.Length != EmbeddingDimension)
        {
            throw new ArgumentException(
                $"An embedding must have {EmbeddingDimension} dimensions, not {embedding.Length}.", nameof(embedding));
        }

        Id = Guid.CreateVersion7();
        DocumentId = documentId;
        Index = index;
        Text = text;
        Location = location;
        Embedding = embedding;
    }

    public Guid Id { get; private set; }

    public Guid DocumentId { get; private set; }

    /// <summary>The chunk's position in its document, from 0.</summary>
    public int Index { get; private set; }

    public string Text { get; private set; }

    public ChunkLocation Location { get; private set; }

    public ReadOnlyMemory<float> Embedding { get; private set; }
}
