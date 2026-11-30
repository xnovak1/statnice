namespace Statnice.Application.Documents.Processing;

/// <summary>
/// The AI provider could not embed a document's chunks (unavailable, an error, a timeout). The failure may pass, so
/// processing tries again later (L3).
/// </summary>
public sealed class EmbeddingFailedException : Exception
{
    public EmbeddingFailedException()
    {
    }

    public EmbeddingFailedException(string message)
        : base(message)
    {
    }

    public EmbeddingFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public EmbeddingFailedException(Guid documentId, Exception innerException)
        : base($"Embedding the chunks of document {documentId} failed.", innerException)
    {
    }
}
